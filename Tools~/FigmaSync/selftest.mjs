// 离线自检：不用 Figma token，构造一棵假节点树跑一遍 spec 转换，
// 产出 Assets/UI/FigmaGen/Sample/demo.spec.json 给 Unity 端做首次验证。
//
//   node selftest.mjs

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { convertNode, SPEC_VERSION } from './figma-spec.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const PROJECT_ROOT = path.resolve(HERE, '..', '..');

function solid(hex) {
  const s = hex.replace('#', '');
  return {
    visible: true,
    type: 'SOLID',
    color: {
      r: parseInt(s.slice(0, 2), 16) / 255,
      g: parseInt(s.slice(2, 4), 16) / 255,
      b: parseInt(s.slice(4, 6), 16) / 255,
      a: s.length >= 8 ? parseInt(s.slice(6, 8), 16) / 255 : 1,
    },
  };
}

function n(name, type, x, y, w, h, extra = {}, children = []) {
  return Object.assign({ name, type, x, y, w, h, children }, extra);
}

function bake(node, ox = 0, oy = 0) {
  node.absoluteBoundingBox = { x: ox + node.x, y: oy + node.y, width: node.w, height: node.h };
  for (const c of node.children || []) bake(c, node.absoluteBoundingBox.x, node.absoluteBoundingBox.y);
  return node;
}

function text(name, x, y, w, h, characters, size, weight, hex, align = 'LEFT') {
  return n(name, 'TEXT', x, y, w, h, {
    characters,
    fills: [solid(hex)],
    style: { fontSize: size, fontWeight: weight, textAlignHorizontal: align, lineHeightPx: size * 1.35, fontFamily: 'Alibaba PuHuiTi' },
  });
}

const root = bake(n('DemoPanel', 'FRAME', 0, 0, 1080, 1920, { fills: [] }, [
  n('BG', 'RECTANGLE', 0, 0, 1080, 1920, { fills: [solid('#1B2130FF')] }),
  n('TopBar', 'RECTANGLE', 0, 0, 1080, 240, { fills: [solid('#2A3350FF')] }),
  text('Title', 64, 72, 952, 88, 'Figma → Unity 测试面板', 64, 700, '#FFFFFFFF'),
  text('SubTitle', 64, 164, 952, 44, 'A 方案：UISpec 驱动生成 World Space 面板', 32, 400, '#A9B4C8FF'),

  n('Card_1', 'FRAME', 64, 300, 952, 220, { fills: [] }, [
    n('CardBG', 'RECTANGLE', 0, 0, 952, 220, { fills: [solid('#252C3DFF')], cornerRadius: 24 }),
    n('Icon', 'RECTANGLE', 40, 40, 140, 140, { fills: [solid('#4C7DFFFF')] }),
    text('CardTitle', 220, 44, 680, 52, '空间不足提示', 40, 700, '#FFFFFFFF'),
    text('CardDesc', 220, 108, 680, 40, '剩余 2.3 GB，清理后可继续', 28, 400, '#A9B4C8FF'),
  ]),

  n('Card_2', 'FRAME', 64, 560, 952, 220, { fills: [] }, [
    n('CardBG', 'RECTANGLE', 0, 0, 952, 220, { fills: [solid('#252C3DFF')], cornerRadius: 24 }),
    n('Icon', 'RECTANGLE', 40, 40, 140, 140, { fills: [solid('#42C08CFF')] }),
    text('CardTitle', 220, 44, 680, 52, '网络状态', 40, 700, '#FFFFFFFF'),
    text('CardDesc', 220, 108, 680, 40, '已连接：earth-vr-dev', 28, 400, '#A9B4C8FF'),
  ]),

  n('Button_Confirm', 'FRAME', 240, 1560, 600, 120, { fills: [] }, [
    n('BtnBG', 'RECTANGLE', 0, 0, 600, 120, { fills: [solid('#3D6BFFFF')], cornerRadius: 60 }),
    text('BtnLabel', 0, 32, 600, 56, '开始生成', 40, 700, '#FFFFFFFF', 'CENTER'),
  ]),
]));

const ctx = { exports: [], warnings: [] };
const children = [];
for (const child of root.children) {
  const c = convertNode(child, { x: root.absoluteBoundingBox.x, y: root.absoluteBoundingBox.y }, ctx);
  if (c) children.push(c);
}

const spec = {
  name: root.name,
  version: SPEC_VERSION,
  frame: { width: 1080, height: 1920, figmaId: 'selftest:0' },
  source: { fileKey: 'selftest', nodeId: '0:1', scale: 1, generatedAt: new Date().toISOString() },
  warnings: ctx.warnings,
  children,
};

const outDir = process.argv[2]
  ? path.resolve(process.argv[2])
  : path.join(PROJECT_ROOT, 'Assets/UI/FigmaGen/Sample');
fs.mkdirSync(outDir, { recursive: true });
const outPath = path.join(outDir, 'demo.spec.json');
fs.writeFileSync(outPath, JSON.stringify(spec, null, 2));

const count = (list) => list.reduce((acc, x) => acc + 1 + count(x.children || []), 0);
console.log('[selftest] 写出 ' + path.relative(PROJECT_ROOT, outPath).replace(/\\/g, '/'));
console.log('[selftest] 节点 ' + count(children) + '，需要导出的切图 ' + ctx.exports.length + ' 张（示例全为纯色/文本，应为 0）');
console.log('[selftest] 顶层类型：' + children.map(c => `${c.name}:${c.type}`).join(', '));
