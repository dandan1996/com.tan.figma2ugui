using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Tan.UI
{
    /// <summary>
    /// 固定步长横向列表：一屏显示 N 个 item，松手后「带阻尼地滑行 + 吸附到最近的整卡」。
    /// 不做无限循环；item 数量可变（运行时动态生成/回收）。
    ///
    /// 运动模型（方案 A：速度阻尼）：
    ///   拖动中  —— 由 ScrollRect 跟手位移，本组件逐帧记录速度；
    ///   松手    —— 初速 = 拖动末速（可甩），按 v *= exp(-damping*dt) 积分滑行；
    ///   收尾    —— 速度衰减到阈值以下时，SmoothDamp 平滑吸附到最近整卡。
    ///
    /// 结构要求：
    ///   List (ScrollRect + RectMask2D + 本组件)
    ///   └─ Content (pivot(0,0.5)，锚点左侧)
    ///       └─ ItemTemplate (隐藏的模板，含 Item 子节点)
    ///           └─ 卡面 / 价格条 …
    ///
    /// 布局：第 i 个 item 的 anchoredPosition.x = i * Step，Step = itemW + spacing。
    /// </summary>
    [RequireComponent(typeof(ScrollRect))]
    [DisallowMultipleComponent]
    public class FixedItemSnapScroll : MonoBehaviour, IBeginDragHandler, IEndDragHandler
    {
        [Header("引用")]
        public RectTransform content;
        public RectTransform itemTemplate;

        [Header("布局")]
        [Tooltip("相邻 item 之间的水平间距（仅当 pitch 未设置时参与计算）")]
        public float spacing = 12f;
        [Tooltip("两个 item 原点的间距（一格）。0 = 用 itemTemplate 宽度 + spacing")]
        public float pitch = 0f;

        [Header("吸附")]
        [Tooltip("收尾吸附时间（秒），越小越干脆")]
        public float snapSmoothTime = 0.12f;
        [Tooltip("松手后吸附到最近整卡")]
        public bool snapOnRelease = true;

        [Header("阻尼滑行")]
        [Tooltip("松手后保留拖动速度（可以甩出去）")]
        public bool flingOnRelease = true;
        [Tooltip("速度指数衰减系数（1/s），越大停得越快")]
        public float damping = 7f;
        [Tooltip("超过这个速度才算「甩」，否则直接吸附（单位：本地像素/秒）")]
        public float flingMinSpeed = 250f;
        [Tooltip("初速上限，防止一甩飞太远")]
        public float maxFlingSpeed = 2500f;

        /// <summary>当前停靠的 item 索引变化时触发。</summary>
        public event Action<int> CurrentItemChanged;

        readonly List<RectTransform> _items = new List<RectTransform>();
        ScrollRect _sr;
        RectTransform _viewport;

        // 运动状态
        bool _dragging;
        bool _snapping;
        bool _flinging;
        float _targetX;
        int _current = -1;

        // 速度（本地像素/秒，正数 = 内容向右）
        float _vel;
        float _lastContentX;
        float _smoothVelX;

        public int Count { get { return _items.Count; } }
        public int CurrentIndex { get { return _current; } }
        public float ItemWidth { get { return itemTemplate != null ? itemTemplate.rect.width : 0f; } }
        public float Step { get { return pitch > 0.01f ? pitch : ItemWidth + spacing; } }

        void Awake()
        {
            EnsureRefs();
            AdoptExisting();
            if (_sr != null && _sr.horizontal) ApplyScrollRectSettings();
            if (_items.Count > 0) SnapTo(0, true);
        }

        /// <summary>
        /// 场景里已经烘好的 Item_* 子节点（编辑器预览 / 美术手摆）接管进来。
        /// _items 不参与序列化，必须在这里重建，否则运行时 Count 为 0、拖不动。
        /// </summary>
        public void AdoptExisting()
        {
            if (_items.Count > 0 || content == null) return;
            var found = new List<RectTransform>();
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform c = content.GetChild(i) as RectTransform;
                if (c == null || c == itemTemplate) continue;
                if (!c.name.StartsWith("Item_")) continue;
                found.Add(c);
            }
            found.Sort((a, b) => a.anchoredPosition.x.CompareTo(b.anchoredPosition.x));
            _items.AddRange(found);
            if (_items.Count > 0)
            {
                _current = 0;
                _targetX = content.anchoredPosition.x;
                _lastContentX = _targetX;
                Relayout();
            }
        }

        /// <summary>按当前 item 数量重算 content 宽度（不重建 item）。</summary>
        public void Relayout()
        {
            EnsureRefs();
            if (content == null) return;
            float step = Step;
            float totalW = _items.Count > 0 ? (_items.Count - 1) * step + ItemWidth : 0f;
            content.sizeDelta = new Vector2(Mathf.Max(totalW, _viewport.rect.width), content.sizeDelta.y);
        }

        /// <summary>编辑器里（非运行态）不会走 Awake，这里做一次惰性解析。</summary>
        void EnsureRefs()
        {
            if (_sr == null) _sr = GetComponent<ScrollRect>();
            if (_sr != null)
            {
                if (_viewport == null) _viewport = _sr.viewport != null ? _sr.viewport : (RectTransform)transform;
                if (content == null) content = _sr.content;
            }
            if (_viewport == null) _viewport = (RectTransform)transform;
        }

        void ApplyScrollRectSettings()
        {
            _sr.horizontal = true;
            _sr.vertical = false;
            _sr.movementType = ScrollRect.MovementType.Clamped;
            // 惯性由本组件自己算（ScrollRect 的 velocity 会和我们改位置打架）
            _sr.inertia = false;
            _sr.viewport = _viewport;
            _sr.content = content;
        }

        // ---------------- 数据 ----------------

        /// <summary>清空并生成 count 个 item。</summary>
        public void SetCount(int count)
        {
            EnsureRefs();
            Clear();
            if (content == null || itemTemplate == null) return;

            itemTemplate.gameObject.SetActive(false);
            itemTemplate.name = "ItemTemplate";
            float step = Step;

            for (int i = 0; i < count; i++)
            {
                RectTransform item = Instantiate(itemTemplate, content);
                item.gameObject.SetActive(true);
                item.name = "Item_" + i;
                item.anchoredPosition = new Vector2(i * step, itemTemplate.anchoredPosition.y);
                _items.Add(item);
            }

            float totalW = count > 0 ? (count - 1) * step + ItemWidth : 0f;
            content.sizeDelta = new Vector2(Mathf.Max(totalW, _viewport.rect.width), content.sizeDelta.y);

            SnapTo(0, true);
        }

        public void Clear()
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i] != null) DestroyNear(_items[i].gameObject);
            }
            _items.Clear();

            // 编辑器里可能还有上一次生成、但不在 _items 里的残留 item（例如装配器预生成的预览项），
            // 一并清掉，只保留模板本身。
            if (content != null)
            {
                for (int i = content.childCount - 1; i >= 0; i--)
                {
                    Transform c = content.GetChild(i);
                    if (itemTemplate != null && c == itemTemplate) continue;
                    if (!c.name.StartsWith("Item_")) continue;
                    DestroyNear(c.gameObject);
                }
            }
            _snapping = false;
            _flinging = false;
            _vel = 0f;
            _current = 0;
            _targetX = 0f;
        }

        static void DestroyNear(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        public RectTransform GetItem(int index)
        {
            if (index < 0 || index >= _items.Count) return null;
            return _items[index];
        }

        /// <summary>测试用：组件右键菜单可以直接把列表撑到 5 个，方便在 Play 模式验证拖动</summary>
        [ContextMenu("测试：撑到 5 个 item")]
        void TestFillFive() { SetCount(5); }

        [ContextMenu("测试：回到 3 个 item")]
        void TestFillThree() { SetCount(3); }

        // ---------------- 吸附 ----------------

        public void Next() { SnapTo(_current + 1, false); }
        public void Previous() { SnapTo(_current - 1, false); }

        public void SnapTo(int index, bool instant)
        {
            EnsureRefs();
            if (_items.Count == 0 || content == null) return;

            float step = Step;
            float vw = _viewport.rect.width;
            float contentW = content.rect.width;
            float minX = Mathf.Min(0f, vw - contentW);

            int maxIndex = Mathf.Max(0, Mathf.CeilToInt((contentW - vw) / Mathf.Max(0.01f, step)));
            index = Mathf.Clamp(index, 0, Mathf.Min(maxIndex, _items.Count - 1));

            _targetX = Mathf.Clamp(-index * step, minX, 0f);
            if (instant)
            {
                Vector2 p = content.anchoredPosition;
                content.anchoredPosition = new Vector2(_targetX, p.y);
                _lastContentX = _targetX;
                _snapping = false;
                _flinging = false;
                _vel = 0f;
                _smoothVelX = 0f;
            }
            else
            {
                _snapping = true;
                _flinging = false;
            }

            if (_current != index)
            {
                _current = index;
                if (CurrentItemChanged != null) CurrentItemChanged(index);
            }
        }

        Vector2 Bounds()
        {
            float vw = _viewport != null ? _viewport.rect.width : 0f;
            float contentW = content != null ? content.rect.width : 0f;
            float minX = Mathf.Min(0f, vw - contentW);
            return new Vector2(minX, 0f);   // x = min, y = max
        }

        int NearestIndex()
        {
            float step = Mathf.Max(0.01f, Step);
            Vector2 b = Bounds();
            int maxIndex = Mathf.Max(0, Mathf.CeilToInt((content.rect.width - _viewport.rect.width) / step));
            int idx = Mathf.RoundToInt(-content.anchoredPosition.x / step);
            return Mathf.Clamp(idx, 0, Mathf.Min(maxIndex, Mathf.Max(0, _items.Count - 1)));
        }

        void Update()
        {
            if (content == null) return;

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            Vector2 p = content.anchoredPosition;

            // 1) 拖动中：只采样速度（位移由 ScrollRect 负责）
            if (_dragging)
            {
                float dx = p.x - _lastContentX;
                float vNow = dx / dt;
                // 指数平滑，避免末帧抖动
                _vel = Mathf.Lerp(_vel, vNow, 0.5f);
                _lastContentX = p.x;
                return;
            }

            // 2) 松手滑行：速度指数衰减 + 位置积分
            if (_flinging)
            {
                Vector2 b = Bounds();
                float nx = p.x + _vel * dt;
                if (nx > b.y) { nx = b.y; _vel = 0f; }
                else if (nx < b.x) { nx = b.x; _vel = 0f; }

                _vel *= Mathf.Exp(-Mathf.Max(0.01f, damping) * dt);
                if (Mathf.Abs(_vel) > 20f) _smoothVelX = _vel;   // 交接给吸附时保持速度连续
                content.anchoredPosition = new Vector2(nx, p.y);
                _lastContentX = nx;

                if (Mathf.Abs(_vel) <= flingMinSpeed * 0.5f || Mathf.Abs(nx - _targetX) < 0.01f)
                {
                    _flinging = false;
                    SnapTo(NearestIndex(), false);
                }
                return;
            }

            // 3) 收尾吸附：SmoothDamp（速度连续，所以看起来是「减速滑进卡位」）
            if (_snapping)
            {
                float nx = Mathf.SmoothDamp(p.x, _targetX, ref _smoothVelX, Mathf.Max(0.01f, snapSmoothTime),
                    Mathf.Infinity, dt);
                if (Mathf.Abs(nx - _targetX) < 0.05f && Mathf.Abs(_smoothVelX) < 2f)
                {
                    nx = _targetX;
                    _smoothVelX = 0f;
                    _snapping = false;
                }
                content.anchoredPosition = new Vector2(nx, p.y);
                _lastContentX = nx;
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            _dragging = true;
            _snapping = false;
            _flinging = false;
            _vel = 0f;
            _smoothVelX = 0f;
            if (content != null) _lastContentX = content.anchoredPosition.x;
            if (_sr != null) _sr.velocity = Vector2.zero;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _dragging = false;
            if (_sr != null) _sr.velocity = Vector2.zero;
            if (content == null || _items.Count == 0) return;

            // 松手速度：拖动末速，限制上限
            float v0 = Mathf.Clamp(_vel, -maxFlingSpeed, maxFlingSpeed);

            if (flingOnRelease && Mathf.Abs(v0) >= flingMinSpeed)
            {
                Vector2 b = Bounds();
                float x = Mathf.Clamp(content.anchoredPosition.x, b.x, b.y);
                content.anchoredPosition = new Vector2(x, content.anchoredPosition.y);

                _vel = v0;
                _smoothVelX = v0;
                _targetX = -NearestIndex() * Step;
                _flinging = true;
                _snapping = false;
                return;
            }

            if (!snapOnRelease) return;
            SnapTo(NearestIndex(), false);
        }
    }
}
