// Figma REST 客户端：只依赖 Node 内置 fetch（Node >= 18）。
const API_ROOT = 'https://api.figma.com/v1';

export function log(...args) {
  console.log(...args);
}

/** 从 Figma 链接里解析 fileKey / nodeId。支持 /file/、/design/、/proto/ 三种路径。 */
export function parseFigmaUrl(input) {
  if (!input) throw new Error('缺少 Figma 链接');
  let url;
  try {
    url = new URL(input);
  } catch {
    throw new Error('不是合法 URL: ' + input);
  }
  const m = url.pathname.match(/\/(?:file|design|proto)\/([A-Za-z0-9]+)/);
  if (!m) throw new Error('URL 里找不到 file key: ' + input);
  const fileKey = m[1];
  const rawNode = url.searchParams.get('node-id');
  const nodeId = rawNode ? rawNode.replace(/-/g, ':') : null;
  return { fileKey, nodeId, url: input };
}

async function requestJson(url, token, attempt = 0) {
  const res = await fetch(url, { headers: { 'X-Figma-Token': token } });
  if (res.status === 429 && attempt < 3) {
    const wait = 3000 * (attempt + 1);
    log(`[figma] 触发限流，${wait}ms 后重试...`);
    await new Promise(r => setTimeout(r, wait));
    return requestJson(url, token, attempt + 1);
  }
  const text = await res.text();
  if (!res.ok) {
    let detail = text.slice(0, 500);
    throw new Error(`Figma API ${res.status} ${res.statusText} -> ${url}\n${detail}`);
  }
  try {
    return JSON.parse(text);
  } catch {
    throw new Error('Figma 返回的不是 JSON（前 300 字符）：' + text.slice(0, 300));
  }
}

/** 取单个节点子树（推荐：只拉需要的那一屏，速度快）。 */
export async function fetchNodeTree(fileKey, nodeId, token) {
  const url = `${API_ROOT}/files/${fileKey}/nodes?ids=${encodeURIComponent(nodeId)}&geometry=paths`;
  const json = await requestJson(url, token);
  const entry = json.nodes && json.nodes[nodeId];
  if (!entry || !entry.document) {
    const keys = json.nodes ? Object.keys(json.nodes) : [];
    throw new Error(`节点 ${nodeId} 没取到，返回的节点有: ${keys.join(', ') || '(无)'}`);
  }
  return entry.document;
}

/** 取整份文件（depth=1 时只有页面列表，用于让用户挑一屏）。 */
export async function fetchFileTree(fileKey, token, depth = 1) {
  const url = `${API_ROOT}/files/${fileKey}?depth=${depth}`;
  return requestJson(url, token);
}

/** 批量导出 PNG，返回 { nodeId: url }。url 是 14 天有效的 CDN 链接，必须立刻下载。 */
export async function exportPngUrls(fileKey, ids, token, scale = 2) {
  const out = {};
  const chunkSize = 40;
  for (let i = 0; i < ids.length; i += chunkSize) {
    const chunk = ids.slice(i, i + chunkSize);
    const url = `${API_ROOT}/images/${fileKey}?ids=${encodeURIComponent(chunk.join(','))}&format=png&scale=${scale}`;
    const json = await requestJson(url, token);
    if (json.err) throw new Error('Figma 导出报错: ' + json.err);
    Object.assign(out, json.images || {});
    if (ids.length > chunkSize) log(`[figma] 导出进度 ${Math.min(i + chunkSize, ids.length)}/${ids.length}`);
  }
  return out;
}

export async function downloadImage(url, attempt = 0) {
  try {
    const res = await fetch(url);
    if (res.status === 429 && attempt < 3) {
      await new Promise(r => setTimeout(r, 2000 * (attempt + 1)));
      return downloadImage(url, attempt + 1);
    }
    if (!res.ok) throw new Error(`下载切图失败 ${res.status} -> ${url}`);
    return Buffer.from(await res.arrayBuffer());
  } catch (e) {
    // CDN 偶发 ECONNRESET / fetch failed，退避重试 3 次
    if (attempt < 3) {
      await new Promise(r => setTimeout(r, 500 * (attempt + 1)));
      return downloadImage(url, attempt + 1);
    }
    throw e;
  }
}

/** 并发跑一批异步任务（默认 6 路），失败不影响其它任务。 */
export async function mapPool(items, limit, worker) {
  const results = new Array(items.length);
  let cursor = 0;
  const runners = new Array(Math.min(limit, items.length) || 1).fill(0).map(async () => {
    for (;;) {
      const i = cursor++;
      if (i >= items.length) return;
      try {
        results[i] = await worker(items[i], i);
      } catch (e) {
        results[i] = { error: e };
      }
    }
  });
  await Promise.all(runners);
  return results;
}
