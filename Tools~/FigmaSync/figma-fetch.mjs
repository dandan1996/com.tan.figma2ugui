#!/usr/bin/env node
// Figma → UISpec 同步器（A 方案第一段）
//
// 用法：
//   node figma-fetch.mjs "https://www.figma.com/design/<key>/<name>?node-id=12-345"
//   node figma-fetch.mjs --file <key> --node 12-345
//
// Token 来源优先级：--token 参数 > 环境变量 FIGMA_TOKEN > Tools/FigmaSync/figma.config.json 的 token
// 输出：<out>/<Screen>/<Screen>.spec.json + <out>/<Screen>/Art/*.png（默认 out = Assets/UI/FigmaGen）

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseFigmaUrl, fetchNodeTree, fetchFileTree, exportPngUrls, downloadImage, mapPool } from './figma-api.mjs';
import { convertNode, attachSprites, sanitizeSlug, isFullBleedLeaf, hasImageFill, scanComponentSets, SPEC_VERSION } from './figma-spec.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const PROJECT_ROOT = path.resolve(HERE, '..', '..');

function argValue(argv, name) {
  const idx = argv.indexOf(name);
  if (idx >= 0 && idx + 1 < argv.length) return argv[idx + 1];
  const pref = name + '=';
  const hit = argv.find(a => a.startsWith(pref));
  return hit ? hit.slice(pref.length) : null;
}

function loadConfig() {
  const p = path.join(HERE, 'figma.config.json');
  if (!fs.existsSync(p)) return {};
  try {
    return JSON.parse(fs.readFileSync(p, 'utf8'));
  } catch (e) {
    console.warn('[warn] figma.config.json 解析失败，忽略：' + e.message);
    return {};
  }
}

const argv = process.argv.slice(2);
const config = loadConfig();
const token = argValue(argv, '--token') || process.env.FIGMA_TOKEN || config.token;
const outDirArg = argValue(argv, '--out') || config.outDir || 'Assets/UI/FigmaGen';
const scale = Number(argValue(argv, '--scale') || config.scale || 2);
const exportImages = !argv.includes('--no-images') && config.exportImages !== false;
const explicitFile = argValue(argv, '--file');
const explicitNode = argValue(argv, '--node');

if (!token) {
  console.error('缺少 Figma Token：\n  - 命令行加 --token <token>，或\n  - 设置环境变量 FIGMA_TOKEN，或\n  - 复制 figma.config.example.json 为 figma.config.json 并填 token');
  process.exit(1);
}

let fileKey = explicitFile;
let nodeId = explicitNode ? explicitNode.replace(/-/g, ':') : null;
const urlArg = argv.find(a => a.startsWith('http'));
if (urlArg) {
  const parsed = parseFigmaUrl(urlArg);
  fileKey = fileKey || parsed.fileKey;
  nodeId = nodeId || parsed.nodeId;
}
if (!fileKey) {
  console.error('缺少 file key：传一个 Figma 链接，或 --file <key>');
  process.exit(1);
}

const outRoot = path.isAbsolute(outDirArg) ? outDirArg : path.join(PROJECT_ROOT, outDirArg);

async function main() {
  if (!nodeId) {
    // 用户只给了文件链接：列出所有画板，让他带 node-id 再跑一次
    console.log('[figma] 链接里没有 node-id，先列出画板列表...\n');
    const file = await fetchFileTree(fileKey, token, 2);
    const rows = [];
    const walk = (n, page) => {
      if (n.type === 'FRAME' || n.type === 'COMPONENT' || n.type === 'SECTION') {
        rows.push({ page, name: n.name, id: n.id.replace(/:/g, '-'), size: `${Math.round(n.absoluteBoundingBox?.width || 0)}x${Math.round(n.absoluteBoundingBox?.height || 0)}` });
      }
      (n.children || []).forEach(c => walk(c, page));
    };
    (file.document.children || []).forEach(page => (page.children || []).forEach(c => walk(c, page.name)));
    console.log('画板列表（复制 id 到链接 ?node-id=<id>）：');
    for (const r of rows) console.log(`  [${r.page}] ${r.name}  node-id=${r.id}  ${r.size}`);
    console.log('\n再执行： node figma-fetch.mjs --file ' + fileKey + ' --node <node-id>');
    return;
  }

  const t0 = Date.now();
  console.log(`[figma] 拉取节点 ${nodeId} ...`);
  const rootNode = await fetchNodeTree(fileKey, nodeId, token);
  const bbox = rootNode.absoluteBoundingBox;
  if (!bbox) throw new Error('选中节点没有 absoluteBoundingBox（可能是 Page 或不可见节点）');

  const ctx = { exports: [], warnings: [] };
  // 先扫一遍组件集合：实例节点要靠它知道自己属于哪套变体（Button 的 Normal/Pressed、Toggle 的 On/Off）。
  scanComponentSets(rootNode, ctx);
  const children = [];
  // 底图策略：auto=只跳过整块「图片填充」的场景截图（设计稿里的纯色/渐变底板是真正的面板底色，要保留）；
  //           keep=全部保留；skip=铺满画板的图层全跳过
  const bgMode = argv.includes('--keep-bg') ? 'keep' : (argv.includes('--skip-bg') ? 'skip' : 'auto');
  const fw = bbox.width;
  const fh = bbox.height;
  for (const child of rootNode.children || []) {
    if (bgMode !== 'keep' && isFullBleedLeaf(child, fw, fh)) {
      const isPhoto = hasImageFill(child);
      if (bgMode === 'skip' || isPhoto) {
        ctx.warnings.push(`已跳过铺满画板的底图 "${child.name}"（${child.type}${isPhoto ? '，图片填充' : ''}）：加 --keep-bg 可保留`);
        continue;
      }
    }
    const c = convertNode(child, { x: bbox.x, y: bbox.y }, ctx);
    if (c) children.push(c);
  }

  const slug = sanitizeSlug(argValue(argv, '--name') || rootNode.name);
  const screenDir = path.join(outRoot, slug);
  let screenRel = path.relative(PROJECT_ROOT, screenDir).replace(/\\/g, '/');
  if (screenRel.startsWith('..') || path.isAbsolute(screenRel)) {
    // 输出目录在工程外（例如先落到 TEMP 再手工拷进 Assets）：spec 里的 sprite 只能是绝对路径，
    // 直接拷进工程会全部找不到图，所以显式警告，拷入时要把前缀改成 Assets 下的相对路径。
    console.warn(`[warn] 输出目录不在工程内，spec 中的 sprite 为绝对路径，拷入 Assets 前需改写：${screenDir}`);
    screenRel = screenDir.replace(/\\/g, '/');
  }
  const artRel = screenRel + '/Art';

  const spec = {
    name: rootNode.name,
    version: SPEC_VERSION,
    frame: { width: Math.round(bbox.width), height: Math.round(bbox.height), figmaId: rootNode.id },
    source: { fileKey, nodeId: rootNode.id, scale, generatedAt: new Date().toISOString() },
    warnings: ctx.warnings,
    children,
  };

  console.log(`[figma] 画板 ${rootNode.name}  ${spec.frame.width}x${spec.frame.height}，导出切图 ${ctx.exports.length} 张`);

  if (exportImages && ctx.exports.length > 0) {
    const artDir = path.join(screenDir, 'Art');
    fs.mkdirSync(artDir, { recursive: true });
    const ids = Array.from(new Set(ctx.exports.map(e => e.figmaId)));
    const urlMap = await exportPngUrls(fileKey, ids, token, scale);

    const used = new Map();
    const fileNameOf = (entry) => {
      const base = `${String(entry.index).padStart(3, '0')}_${entry.name}`;
      const n = used.get(base) || 0;
      used.set(base, n + 1);
      const suffix = n === 0 ? '' : `_${n}`;
      return `${base}${suffix}@${scale}x.png`;
    };

    let downloaded = 0;
    const results = await mapPool(ctx.exports, 6, async (entry) => {
      const url = urlMap[entry.figmaId];
      if (!url) return 'no-url';
      const file = fileNameOf(entry);
      const buf = await downloadImage(url);
      fs.writeFileSync(path.join(artDir, file), buf);
      entry.fileName = file;
      return 'ok';
    });
    results.forEach((r, i) => {
      if (r === 'ok') { downloaded += 1; return; }
      const entry = ctx.exports[i];
      const reason = r === 'no-url' ? '无 URL' : (r && r.error ? r.error.message : '未知错误');
      console.warn(`  [warn] 切图失败: ${entry.name} (${entry.figmaId}) -> ${String(reason).slice(0, 120)}`);
    });
    attachSprites(spec, ctx.exports, urlMap, artRel, e => e.fileName);
    console.log(`[figma] 切图下载完成 ${downloaded}/${ids.length}，目录 ${artRel}`);
    if (argv.includes('--debug-raw')) {
      // 原始节点树很大（几 MB），默认不落盘，只在排查问题时加 --debug-raw
      fs.writeFileSync(path.join(screenDir, 'figma-raw.json'), JSON.stringify({ fileKey, nodeId: rootNode.id, tree: rootNode }, null, 1));
    }
  }

  fs.mkdirSync(screenDir, { recursive: true });
  const specPath = path.join(screenDir, `${slug}.spec.json`);
  fs.writeFileSync(specPath, JSON.stringify(spec, null, 2));
  const rel = path.relative(PROJECT_ROOT, specPath).replace(/\\/g, '/');

  const countByType = {};
  const walkCount = (n) => {
    countByType[n.type] = (countByType[n.type] || 0) + 1;
    (n.children || []).forEach(walkCount);
  };
  children.forEach(walkCount);

  console.log('\n完成：' + rel);
  console.log('节点统计：' + JSON.stringify(countByType) + `  用时 ${((Date.now() - t0) / 1000).toFixed(1)}s`);
  if (ctx.warnings.length > 0) {
    console.log(`\n[注意] ${ctx.warnings.length} 条保真度警告（已写进 spec.warnings，Unity 生成时会一并显示）：`);
    ctx.warnings.slice(0, 10).forEach(w => console.log('  · ' + w));
  }
  console.log('\n下一步：Unity 菜单 Tools/Figma → UGUI/生成 Prefab，选这个 spec 文件。');
}

main().catch(err => {
  console.error('[error] ' + err.message);
  process.exit(1);
});
