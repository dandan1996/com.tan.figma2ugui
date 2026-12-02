// Figma 节点树 -> UISpec JSON（与 Unity 端 Assets/Editor/FigmaUGUI/FigmaUISpec.cs 对应）
//
// 坐标口径：每个节点的 rect 相对「父节点左上角」，y 向下，单位 = Figma 像素。
// UISpec 里节点类型只有四种：group / rect / image / text。
// ctx.exports 收集需要导出的节点（每项带 specNode 引用），导出完成后由 attachSprites() 回填 sprite。

export const SPEC_VERSION = 1;

const CONTAINER_TYPES = new Set([
  'FRAME', 'GROUP', 'SECTION', 'COMPONENT', 'COMPONENT_SET', 'INSTANCE',
]);

function round(v, digits = 2) {
  if (typeof v !== 'number' || !isFinite(v)) return 0;
  const p = Math.pow(10, digits);
  return Math.round(v * p) / p;
}

export function colorToHex(c) {
  if (!c) return null;
  const to = v => Math.max(0, Math.min(255, Math.round((v || 0) * 255)));
  const hex = n => n.toString(16).padStart(2, '0').toUpperCase();
  return '#' + hex(to(c.r)) + hex(to(c.g)) + hex(to(c.b)) + hex(to(c.a === undefined ? 1 : c.a));
}

/** 取最上面一层可见纯色填充；没有则返回 null。
 *  注意：Figma 的「填充 opacity」和颜色自身的 alpha 是两套值（常见于遮罩层，如黑色 40% 蒙版），
 *  Unity 侧只有一个 Image.color，这里把两者相乘折进 alpha，否则遮罩会变成不透明纯黑盖死整块面板。 */
function solidFillColor(node) {
  if (!Array.isArray(node.fills)) return null;
  for (let i = node.fills.length - 1; i >= 0; i--) {
    const f = node.fills[i];
    if (f.visible === false) continue;
    if (f.type === 'SOLID' && f.color) {
      const fillOpacity = typeof f.opacity === 'number' ? f.opacity : 1;
      const alpha = (f.color.a === undefined ? 1 : f.color.a) * fillOpacity;
      return colorToHex({ r: f.color.r, g: f.color.g, b: f.color.b, a: alpha });
    }
  }
  return null;
}

function hasVisibleFills(node) {
  return Array.isArray(node.fills) && node.fills.some(f => f.visible !== false && f.type !== 'NONE');
}

function hasVisibleStrokes(node) {
  return Array.isArray(node.strokes) && node.strokes.some(s => s.visible !== false && s.type !== 'NONE');
}

function hasVisibleEffects(node) {
  return Array.isArray(node.effects) && node.effects.some(e => e.visible !== false);
}

/** 纯色 Image 无法还原的填充类型（渐变/图片）。 */
function hasComplexFill(node) {
  if (!Array.isArray(node.fills)) return false;
  return node.fills.some(f => {
    if (f.visible === false) return false;
    return f.type === 'GRADIENT_LINEAR' || f.type === 'GRADIENT_RADIAL'
      || f.type === 'GRADIENT_ANGULAR' || f.type === 'GRADIENT_DIAMOND' || f.type === 'IMAGE';
  });
}

function cornerRadiusOf(node) {
  if (typeof node.cornerRadius === 'number' && node.cornerRadius > 0) return node.cornerRadius;
  if (Array.isArray(node.rectangleCornerRadii)) {
    const max = Math.max.apply(null, node.rectangleCornerRadii);
    return max > 0 ? max : 0;
  }
  return 0;
}

export function sanitizeName(name, fallback) {
  const s = String(name || '').replace(/[^A-Za-z0-9_-]+/g, '_').replace(/^_+|_+$/g, '');
  return s || fallback || 'Node';
}

function textStyleOf(node) {
  const style = node.style || {};
  const fontSize = style.fontSize || 14;
  let lineHeight = style.lineHeightPx;
  if (!lineHeight || style.lineHeightUnit === 'AUTO') lineHeight = fontSize * 1.2;
  let align = 'left';
  if (style.textAlignHorizontal === 'CENTER') align = 'center';
  else if (style.textAlignHorizontal === 'RIGHT') align = 'right';
  else if (style.textAlignHorizontal === 'JUSTIFIED') align = 'center';
  // Figma 文本框有独立的垂直对齐（TOP/CENTER/BOTTOM）；只导水平会让居中文本框在 Unity 里贴顶。
  let valign = 'top';
  if (style.textAlignVertical === 'CENTER') valign = 'center';
  else if (style.textAlignVertical === 'BOTTOM') valign = 'bottom';
  const out = {
    content: node.characters || '',
    size: round(fontSize),
    family: style.fontFamily || '',
    weight: typeof style.fontWeight === 'number' ? style.fontWeight : 400,
    lineHeight: round(lineHeight),
    align,
    valign,
    color: solidFillColor(node) || '#FFFFFFFF',
    wrap: node.textAutoResize !== 'WIDTH_AND_HEIGHT',
    letterSpacing: round(style.letterSpacing || 0),
  };
  // 文字描边（Figma strokes）：999天 这种黄字压深蓝描边，Unity 侧用 TMP outline 还原
  const stroke = (node.strokes || []).find((s) => s && s.visible !== false && s.type === 'SOLID');
  if (stroke && node.strokeWeight > 0) {
    out.stroke = { color: colorToHex(stroke.color), width: round(node.strokeWeight * 100) / 100 };
  }
  // Figma 的「同一段文字里局部改色/改字重」在 REST 里是 characterStyleOverrides + styleOverrideTable。
  // 不导出来的话，设计里「剩余内存空间(深灰粗)+是否有20G(橙)」会被拼成单色单字重。
  const runs = textRunsOf(node);
  if (runs) out.runs = runs;
  return out;
}

/** 把 characterStyleOverrides 归并成连续区间，返回 [{s,e,c,w}]（s/e 为字符下标，c=#RRGGBBAA，w=字重）。 */
function textRunsOf(node) {
  const ov = node.characterStyleOverrides;
  const table = node.styleOverrideTable;
  if (!Array.isArray(ov) || ov.length === 0 || !table) return null;
  const chars = node.characters || '';
  const runs = [];
  let i = 0;
  while (i < ov.length && i < chars.length) {
    const id = ov[i];
    let j = i + 1;
    while (j < ov.length && j < chars.length && ov[j] === id) j++;
    const ovr = table[String(id)];
    if (id !== 0 && ovr) {
      const run = { s: i, e: j };
      const fill = (ovr.fills || []).find((f) => f.visible !== false && f.type === 'SOLID');
      if (fill && fill.color) {
        const a = (fill.color.a === undefined ? 1 : fill.color.a) * (typeof fill.opacity === 'number' ? fill.opacity : 1);
        run.c = colorToHex({ r: fill.color.r, g: fill.color.g, b: fill.color.b, a });
      }
      if (typeof ovr.fontWeight === 'number') run.w = ovr.fontWeight;
      if (run.c || run.w) runs.push(run);
    }
    i = j;
  }
  return runs.length ? runs : null;
}

/** 命名约定：名字里含 Button/Btn 的节点 → Unity 里加 Button 组件（与 UnityFigmaBridge 的口径一致）。 */
function isInteractiveName(name) {
  return /button|btn/i.test(String(name || ''));
}

// ---------------------------------------------------------------------------
// 结构信号（设计交接规范：结构优先、命名兜底）
// 这里只负责"把设计稿说出来的事翻译成字段"，不判断该挂什么组件——组件映射在 Unity 端做。
// ---------------------------------------------------------------------------

/** layoutSizing 取值收敛：FIXED / HUG / FILL，缺省按 FIXED。 */
function sizingOf(value) {
  if (value === 'HUG' || value === 'FILL') return value;
  return 'FIXED';
}

/** Auto Layout → { mode, wrap, spacing, pad*, primaryAlign, counterAlign, sizeH, sizeV, grow }。 */
function layoutOf(node) {
  const mode = node.layoutMode;
  if (!mode || mode === 'NONE') return null;
  return {
    mode,
    wrap: node.layoutWrap === 'WRAP' || mode === 'GRID',
    spacing: round(node.itemSpacing || 0),
    counterSpacing: round(node.counterAxisSpacing || 0),
    padL: round(node.paddingLeft || 0),
    padT: round(node.paddingTop || 0),
    padR: round(node.paddingRight || 0),
    padB: round(node.paddingBottom || 0),
    primaryAlign: node.primaryAxisAlignItems || 'MIN',
    counterAlign: node.counterAxisAlignItems || 'MIN',
    sizeH: sizingOf(node.layoutSizingHorizontal),
    sizeV: sizingOf(node.layoutSizingVertical),
    grow: round(node.layoutGrow || 0, 3),
  };
}

/** 变体名里最后一个 "属性=值" 的值（如 "State=Pressed" → "Pressed"）。 */
function variantValueOf(name) {
  const m = String(name || '').match(/=\s*([^,=]+)\s*$/);
  return m ? m[1].trim() : null;
}

/**
 * 预扫描组件集合：COMPONENT_SET 的子组件名就是变体值（如 Normal / Pressed / On / Off）。
 * 必须在 convertNode 之前跑一遍，否则实例节点查不到自己属于哪套变体。
 */
export function scanComponentSets(node, ctx) {
  if (!node || !ctx) return;
  if (!ctx.components) ctx.components = {};
  if (node.type === 'COMPONENT_SET') {
    const options = [];
    for (const child of node.children || []) {
      const v = variantValueOf(child.name);
      if (v && !options.includes(v)) options.push(v);
    }
    const props = node.componentPropertyDefinitions || {};
    for (const key of Object.keys(props)) {
      const p = props[key];
      if (p && p.type === 'VARIANT' && Array.isArray(p.variantOptions)) {
        for (const v of p.variantOptions) if (!options.includes(v)) options.push(v);
      }
    }
    ctx.components[node.id] = { name: node.name, options };
  }
  for (const child of node.children || []) scanComponentSets(child, ctx);
}

/** 组件/变体信号 → { id, set?, variants? }；无组件信息返回 null。 */
function componentOf(node, ctx) {
  if (!node) return null;
  if (node.type === 'INSTANCE') {
    const def = ctx && ctx.components ? ctx.components[node.componentId] : null;
    const out = { id: node.componentId };
    if (def) {
      out.set = def.name;
      if (def.options && def.options.length) out.variants = def.options.slice();
    }
    const own = variantValueOf(node.name);
    if (own) out.current = own;
    return out;
  }
  if (node.type === 'COMPONENT' || node.type === 'COMPONENT_SET') {
    const def = ctx && ctx.components ? ctx.components[node.id] : null;
    const out = { id: node.id };
    if (def && def.options && def.options.length) out.variants = def.options.slice();
    if (def && def.name) out.set = def.name;
    const own = variantValueOf(node.name);
    if (own) out.current = own;
    return out;
  }
  return null;
}

/** 主填充类型：SOLID / GRADIENT / IMAGE（无可见填充返回 null）。 */
function fillTypeOf(node) {
  if (!Array.isArray(node.fills)) return null;
  const fill = node.fills.find(f => f && f.visible !== false);
  if (!fill) return null;
  if (fill.type === 'SOLID') return 'SOLID';
  if (fill.type === 'IMAGE') return 'IMAGE';
  if (typeof fill.type === 'string' && fill.type.indexOf('GRADIENT') === 0) return 'GRADIENT';
  return null;
}

/** 是否有原型连线（ON_CLICK / ON_DRAG ...）——按钮变体的第二重证据。 */
function hasReactions(node) {
  return Array.isArray(node.reactions) && node.reactions.length > 0;
}

const TEXT_TYPE = new Set(['TEXT']);
const VECTOR_TYPE = new Set(['VECTOR', 'BOOLEAN_OPERATION', 'ELLIPSE', 'STAR', 'REGULAR_POLYGON', 'LINE']);

function subtreeHasType(node, types) {
  if (types.has(node.type)) return true;
  return (node.children || []).some(c => subtreeHasType(c, types));
}

/**
 * 图标类实例（INSTANCE/COMPONENT）：尺寸不大、子树里没有文字、且靠矢量/描边/渐变成形。
 * 这种实例展开成几十个节点没有意义，直接整块导出成一张 PNG 当 Image 用，保真而且 prefab 干净。
 */
function shouldFlattenIcon(node, bbox, ctx) {
  if (!ctx || ctx.flattenIconInstances === false) return false;
  if (node.type !== 'INSTANCE' && node.type !== 'COMPONENT') return false;
  const maxSize = ctx.iconMaxSize || 320;
  if (Math.max(bbox.width, bbox.height) > maxSize) return false;
  if (subtreeHasType(node, TEXT_TYPE)) return false;
  return subtreeHasType(node, VECTOR_TYPE) || hasVisibleStrokes(node) || hasComplexFill(node);
}

/** 铺满整帧的底图（场景截图 / 整块底色）：叶子节点 + 覆盖画板尺寸。 */
export function isFullBleedLeaf(node, frameW, frameH) {
  const b = node && node.absoluteBoundingBox;
  if (!b) return false;
  if (b.width < frameW - 2 || b.height < frameH - 2) return false;
  return !(node.children && node.children.length);
}

/** 是否是图片填充（照片/截图），区别于纯色或渐变底板。 */
export function hasImageFill(node) {
  return Array.isArray(node.fills) && node.fills.some(f => f.visible !== false && f.type === 'IMAGE');
}

function pushExport(ctx, node, bbox, specNode, kindTag) {
  const index = ctx.exports.length + 1;
  ctx.exports.push({
    figmaId: node.id,
    index,
    name: sanitizeName(node.name, 'slice'),
    width: Math.round(bbox.width),
    height: Math.round(bbox.height),
    specNode,
    kind: kindTag,
  });
}

/**
 * 转换单个节点；parentAbs = 父节点绝对坐标（左上角）。
 * 返回 UISpec 节点对象，或 null（不可见/无几何）。
 */
export function convertNode(node, parentAbs, ctx) {
  if (!node || node.visible === false) return null;
  // Figma 里 opacity=0 的图层不参与渲染（常见于同一位置叠放的多个变体），整条子树都别导
  if (typeof node.opacity === 'number' && node.opacity <= 0.001) return null;
  // 蒙版形状本身不画出来，它只负责裁剪兄弟节点（见下面的 clip 处理）
  if (node.isMask === true) return null;
  const bbox = node.absoluteBoundingBox;
  if (!bbox) return null;

  const abs = { x: bbox.x, y: bbox.y };
  const rect = {
    x: round(abs.x - parentAbs.x),
    y: round(abs.y - parentAbs.y),
    w: round(bbox.width),
    h: round(bbox.height),
  };

  // 节点自身尺寸（未旋转）。Figma REST 多数节点带 size；缺了就按 bbox 与旋转角反解，再不行退回 bbox。
  const rotRad = typeof node.rotation === 'number' ? node.rotation : 0;
  let ownW = rect.w, ownH = rect.h;
  if (node.size && typeof node.size.x === 'number' && typeof node.size.y === 'number') {
    ownW = round(node.size.x);
    ownH = round(node.size.y);
  } else if (Math.abs(rotRad) > 1e-6) {
    const c = Math.abs(Math.cos(rotRad)), s = Math.abs(Math.sin(rotRad));
    const det = c * c - s * s;
    if (Math.abs(det) > 0.01) {
      ownW = round((c * rect.w - s * rect.h) / det);
      ownH = round((c * rect.h - s * rect.w) / det);
    }
  }
  if (!(ownW > 0) || !(ownH > 0)) { ownW = rect.w; ownH = rect.h; }

  const out = {
    name: node.name || node.type,
    type: 'group',
    rect,
    // 未旋转的节点尺寸；rect 仍是 bbox（定位用），两者在旋转节点上不同
    size: { w: ownW, h: ownH },
    // 角度制，直接给 Unity 用（rad 当 deg 是上一版错位的根因之一）
    rotationDeg: round(rotRad * 180 / Math.PI, 2),
    opacity: round(typeof node.opacity === 'number' ? node.opacity : 1, 3),
    rotation: round(rotRad, 3),
    figmaId: node.id,
    figmaType: node.type,
    raycast: false,
    children: [],
  };
  if (node.clipsContent) out.clip = true;
  if (isInteractiveName(node.name)) out.interactive = true;

  // ---- 结构信号（供 Unity 端「结构优先、命名兜底」判定控件类型）----
  const layout = layoutOf(node);
  if (layout) out.layout = layout;
  const component = componentOf(node, ctx);
  if (component) out.component = component;
  if (hasReactions(node)) out.hasReactions = true;
  const fillType = fillTypeOf(node);
  if (fillType) out.fillType = fillType;
  if (hasVisibleStrokes(node) || hasVisibleEffects(node)) out.hasStroke = true;
  const radius = cornerRadiusOf(node);
  if (radius > 0) out.cornerRadius = round(radius, 1);

  if (node.type === 'TEXT') {
    out.type = 'text';
    out.text = textStyleOf(node);
    delete out.children;
    return out;
  }

  const children = Array.isArray(node.children) ? node.children : [];
  const isContainer = CONTAINER_TYPES.has(node.type);
  const color = solidFillColor(node);

  // 0) 图标类实例整块导成 PNG（见 shouldFlattenIcon）
  if (shouldFlattenIcon(node, bbox, ctx)) {
    out.type = 'image';
    delete out.children;
    pushExport(ctx, node, bbox, out, 'icon');
    return out;
  }

  const selfVisual = hasVisibleFills(node) || hasVisibleStrokes(node) || hasVisibleEffects(node);
  // 空节点（无子节点、无任何视觉）直接丢掉，避免生成一堆空 GameObject / 透明切图
  if (!isContainer && children.length === 0 && !selfVisual) return null;

  // 1) 有子节点的容器：自身纯色填充压成一个子 rect 铺底（Figma 导出整帧会把子节点一起烘进去，不能用），
  //    子节点保持活节点，圆角由 Unity 端生成九宫格贴图还原。
  if (isContainer && children.length > 0) {
    // 蒙版组：第一个 isMask 子节点决定裁剪形状，兄弟节点要被裁在里面（对应 Unity 的 RectMask2D）
    if (children.some(c => c.isMask === true)) {
      out.clip = true;
      ctx.maskCount = (ctx.maskCount || 0) + 1;
    }
    if (color) {
      out.children.push({
        name: '__bg__',
        type: 'rect',
        rect: { x: 0, y: 0, w: rect.w, h: rect.h },
        opacity: 1,
        rotation: 0,
        figmaId: node.id,
        figmaType: node.type + '_BG',
        raycast: false,
        ...(radius > 0 ? { cornerRadius: round(radius, 1) } : {}),
        color,
      });
    } else if (selfVisual) {
      ctx.warnings.push(
        `${node.type} "${node.name}" 的填充不是纯色（渐变/图片）或带描边/阴影，子节点模式下无法还原，已丢弃该背景`,
      );
    }
    for (const child of children) {
      const converted = convertNode(child, abs, ctx);
      if (converted) out.children.push(converted);
    }
    return out;
  }

  // 2) 纯色且无描边/无效果 → rect（圆角交给 Unity 端生成的九宫格贴图）
  const flatten = hasVisibleStrokes(node) || hasVisibleEffects(node) || hasComplexFill(node)
    || (!color && hasVisibleFills(node));

  if (color && !flatten) {
    out.type = 'rect';
    out.color = color;
    delete out.children;
    return out;
  }

  // 3) 其余一律导出成 PNG（渐变、描边、阴影、圆角、矢量、图标、图片填充）
  out.type = 'image';
  delete out.children;
  if (color) out.color = color; // 仅作参考，Image 用 sprite 画
  pushExport(ctx, node, bbox, out, 'image');
  return out;
}

/** 导出完成后回填 sprite 路径（posix 风格，相对工程根）；只回填真正下载成功的条目。 */
export function attachSprites(spec, exportEntries, urlMap, assetDirRel, fileNameOf) {
  let bound = 0;
  for (const entry of exportEntries) {
    const url = urlMap[entry.figmaId];
    if (!url) continue;
    const fileName = fileNameOf(entry);
    if (!fileName) continue;
    entry.specNode.sprite = assetDirRel + '/' + fileName;
    bound += 1;
  }
  return bound;
}

export function sanitizeSlug(name) {
  const s = String(name || '').replace(/[^A-Za-z0-9_-]+/g, '_').replace(/^_+|_+$/g, '');
  return s || 'FigmaScreen';
}
