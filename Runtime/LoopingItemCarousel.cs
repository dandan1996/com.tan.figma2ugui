using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Tan.UI
{
    /// <summary>
    /// 无缝循环的横向卡片列表（世界空间 3D UI）。
    /// - 视觉槽位固定 N 个（默认 5），内容按环形索引取数据 → 首尾相连，没有边界；
    /// - 弧形效果只用 Z 深度：中间槽最深（离相机最远），两边最浅；不动缩放；
    /// - 拖动 + 松手吸附到最近槽；点击某个 item 直接"弹到中间"；左右箭头 = 焦点 ±1。
    /// </summary>
    [DisallowMultipleComponent]
    public class LoopingItemCarousel : MonoBehaviour, IBeginDragHandler, IEndDragHandler, IDragHandler
    {
        [Header("结构")]
        public RectTransform viewport;
        public RectTransform track;
        public RectTransform itemTemplate;
        public Button arrowPrev;
        public Button arrowNext;

        [Header("选中框（跟随中心槽）")]
        public RectTransform selectionFrame;
        public RectTransform selectionLabel;
        [Tooltip("选中黄条上的名字文本，焦点变化时自动更新")]
        public TMPro.TMP_Text selectionName;

        [Header("布局")]
        [Tooltip("可视槽位数量（奇数，默认 5）")]
        public int visibleSlots = 5;
        [Tooltip("相邻两槽的 X 间距")]
        public float xStep = 238f;
        [Tooltip("中间槽的 Z（正值=离相机更远，视觉上更小）")]
        public float depthCenter = 180f;
        [Tooltip("最外侧槽的 Z")]
        public float depthEdge = 0f;
        [Tooltip("相机到画布平面的距离（透视补偿用；== 画布 z - 相机 z）")]
        public float perspectiveDistance = 932.6f;

        [Header("数据")]
        [Tooltip("编辑器预置的预览数据；运行时若没人调 SetItems，就用这份兜底，避免列表空着/槽位乱叠")]
        public List<GameItemData> previewItems = new List<GameItemData>();

        [Header("手感")]
        [Tooltip("松手后的滑行阻尼（越大停得越快）")]
        public float damping = 7f;
        [Tooltip("松手速度低于该值(格/秒)就直接吸附")]
        public float flingMinSpeed = 2.2f;
        [Tooltip("吸附收敛时间")]
        public float snapSmoothTime = 0.12f;
        [Tooltip("手势/箭头的目标速度上限(格/秒)")]
        public float maxFlingSpeed = 14f;

        /// <summary>焦点变化（参数=数据下标，已取模）。</summary>
        public event Action<int> FocusChanged;
        /// <summary>点击某个槽位（参数=数据下标）。</summary>
        public event Action<int> ItemClicked;

        readonly List<RectTransform> _slots = new List<RectTransform>();
        readonly List<GameItemView> _views = new List<GameItemView>();
        readonly List<int> _slotIndex = new List<int>();

        IList<GameItemData> _items;
        float _scroll;      // 连续焦点位置，单位=格
        float _target;
        float _flingVel;    // 格/秒
        float _smoothVel;
        bool _dragging;
        bool _ready;
        bool _settled;
        int _lastFocus = int.MinValue;
        float _frameBaseY = float.NaN;
        float _labelBaseY = float.NaN;

        public int Count { get { return _items == null ? 0 : _items.Count; } }
        public int FocusIndex { get { return Wrap(Mathf.RoundToInt(_scroll)); } }

        void Awake()
        {
            EnsureSlots();
            if (_items == null && previewItems != null && previewItems.Count > 0) SetItems(previewItems, 0);
            if (arrowPrev != null) { arrowPrev.onClick.RemoveListener(Previous); arrowPrev.onClick.AddListener(Previous); }
            if (arrowNext != null) { arrowNext.onClick.RemoveListener(Next); arrowNext.onClick.AddListener(Next); }
        }

        void OnEnable() { EnsureSlots(); Layout(); }

        void Update()
        {
            if (!_ready) return;
            float dt = Time.unscaledDeltaTime;
            if (_dragging)
            {
                _settled = false;
                Layout();
                NotifyFocus();
                return;
            }

            if (Mathf.Abs(_flingVel) > 0.01f)
            {
                _scroll += _flingVel * dt;
                _flingVel *= Mathf.Exp(-damping * dt);
                if (Mathf.Abs(_flingVel) <= flingMinSpeed) { _flingVel = 0f; _target = Mathf.Round(_scroll); }
            }
            else
            {
                _scroll = Mathf.SmoothDamp(_scroll, _target, ref _smoothVel, snapSmoothTime, Mathf.Infinity, dt);
                if (Mathf.Abs(_scroll - _target) < 0.0015f) { _scroll = _target; _smoothVel = 0f; }
            }

            // 只有“没在拖、没在滑、已经贴到整数格”才算停稳 —— 停稳才让中间项显示选中框
            _settled = Mathf.Abs(_scroll - _target) < 0.002f && Mathf.Abs(_flingVel) < 0.01f;

            Layout();
            NotifyFocus();
        }

        /// <summary>换数据：内容数量可变，槽位复用。</summary>
        public void SetItems(IList<GameItemData> items, int focusIndex = 0)
        {
            EnsureSlots();
            _items = items;
            _scroll = focusIndex;
            _target = focusIndex;
            _flingVel = 0f;
            _smoothVel = 0f;
            _lastFocus = int.MinValue;
            _frameBaseY = float.NaN;
            _labelBaseY = float.NaN;
            for (int i = 0; i < _slotIndex.Count; i++) _slotIndex[i] = int.MinValue;
            _settled = true;
            Layout();
            NotifyFocus();
        }

        /// <summary>把某个数据项弹到中间。</summary>
        public void CenterOn(int dataIndex, bool immediate = false)
        {
            if (Count <= 0) return;
            int from = Mathf.RoundToInt(_scroll);
            int delta = WrapDelta(dataIndex - Wrap(from), Count);
            _target = from + delta;
            _flingVel = 0f;
            if (immediate) { _scroll = _target; _settled = true; Layout(); NotifyFocus(); }
        }

        public void Next() { _target = Mathf.RoundToInt(_scroll) + 1; _flingVel = 0f; }
        public void Previous() { _target = Mathf.RoundToInt(_scroll) - 1; _flingVel = 0f; }

        // ---- 拖拽 ----
        public void OnBeginDrag(PointerEventData e) { if (!_ready) return; _dragging = true; _flingVel = 0f; _smoothVel = 0f; }

        public void OnDrag(PointerEventData e)
        {
            if (!_ready) return;
            _scroll -= e.delta.x / Mathf.Max(1f, xStep);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!_ready) return;
            _dragging = false;
            // 用松手时的拖动速度当初速（格/秒）
            float v = -e.delta.x / Mathf.Max(1f, xStep) / Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            v = Mathf.Clamp(v, -maxFlingSpeed, maxFlingSpeed);
            if (Mathf.Abs(v) >= flingMinSpeed) { _flingVel = v; _target = Mathf.Round(_scroll); }
            else { _flingVel = 0f; _target = Mathf.Round(_scroll); }
        }

        // ---- 内部 ----
        void EnsureSlots()
        {
            if (_ready) return;
            if (visibleSlots < 3) visibleSlots = 3;
            if (visibleSlots % 2 == 0) visibleSlots++;
            if (track == null || itemTemplate == null) return;

            itemTemplate.gameObject.SetActive(false);

            _slots.Clear(); _views.Clear(); _slotIndex.Clear();

            // 编辑器里已经生成并保存到场景的槽：直接接管，**不要**再克隆一遍（否则运行时会多出一套叠在中间）
            var existing = new List<RectTransform>();
            for (int i = 0; i < track.childCount; i++)
            {
                RectTransform c = track.GetChild(i) as RectTransform;
                if (c == null || c == itemTemplate) continue;
                if (!c.name.StartsWith("Item_")) continue;
                existing.Add(c);
            }
            existing.Sort((a, b) => a.anchoredPosition.x.CompareTo(b.anchoredPosition.x));
            for (int i = 0; i < existing.Count; i++) AddSlot(existing[i]);

            // 不够就补到可见槽数
            while (_slots.Count < visibleSlots) AddSlot(CreateSlot(_slots.Count));

            _ready = true;
        }

        RectTransform CreateSlot(int index)
        {
            RectTransform slot = Instantiate(itemTemplate, track);
            slot.name = "Item_" + index;
            slot.anchoredPosition3D = Vector3.zero;
            slot.localScale = Vector3.one;
            slot.localRotation = Quaternion.identity;
            slot.gameObject.SetActive(true);
            return slot;
        }

        void AddSlot(RectTransform slot)
        {
            int captured = _slots.Count;
            _slots.Add(slot);
            _views.Add(slot.GetComponent<GameItemView>());
            _slotIndex.Add(int.MinValue);

            Button b = slot.GetComponent<Button>();
            if (b == null) b = slot.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => OnSlotClicked(captured));
        }

        void OnSlotClicked(int slot)
        {
            int idx = (slot >= 0 && slot < _slotIndex.Count) ? _slotIndex[slot] : -1;
            if (idx < 0) return;
            CenterOn(idx);
            if (ItemClicked != null) ItemClicked(idx);
        }

        void Layout()
        {
            if (!_ready || _items == null || _items.Count == 0) return;
            int n = _items.Count;
            int center = visibleSlots / 2;
            int baseIndex = Mathf.RoundToInt(_scroll);
            float frac = _scroll - baseIndex;      // -0.5..0.5

            // 透视补偿：卡片往 +z 推远后，会朝屏幕中心收缩，整排会“洼”下去。
            // 这里把每个槽的 y 按 (槽世界 y × z / 相机距离) 反向补回，保证所有卡片中心始终落在同一条设计基准线上，
            // 只有尺寸随深度变化（视觉上就是设计稿那种「中间小、两边大」的弧形）。
            Canvas cv = viewport != null ? viewport.GetComponentInParent<Canvas>() : null;
            float canvasY = cv != null ? cv.transform.position.y : 0f;
            float rowWorldY = (track != null ? track.position.y : transform.position.y) - canvasY;

            for (int j = 0; j < _slots.Count; j++)
            {
                int rel = j - center;
                float rx = rel - frac;             // 相对中心的连续偏移（格）
                float t = Mathf.Clamp01(Mathf.Abs(rx) / Mathf.Max(1f, center));
                float z = Mathf.Lerp(depthCenter, depthEdge, t);
                float yComp = rowWorldY * z / Mathf.Max(1f, perspectiveDistance);

                RectTransform rt = _slots[j];
                rt.anchoredPosition3D = new Vector3(rx * xStep, yComp, z);

                int idx = Wrap(baseIndex + rel);
                if (_slotIndex[j] != idx)
                {
                    _slotIndex[j] = idx;
                    if (_views[j] != null)
                    {
                        _views[j].AutoBind();      // 编辑器里没有 Awake，这里兜底收集引用
                        _views[j].Bind(_items[idx]);
                    }
                }

                // 选中状态：只有“停稳 + 正好在中心”的那一项显示选中框与黄条；
                // 滑动/回弹过程中全部隐藏（选中框跟着 item 走，所以它是 item 的子节点）
                bool isCenter = _settled && Mathf.Abs(rx) < 0.01f;
                if (_views[j] != null)
                {
                    _views[j].AutoBind();
                    _views[j].SetSelected(isCenter);
                }
            }

            // 选中框 / 选中标签：固定在中心槽的平面（z 与中心槽一致，透视缩放才和卡片对得上）
            float frameComp = rowWorldY * depthCenter / Mathf.Max(1f, perspectiveDistance);
            if (selectionFrame != null)
            {
                if (float.IsNaN(_frameBaseY)) _frameBaseY = selectionFrame.anchoredPosition.y;
                Vector3 fp = selectionFrame.anchoredPosition;
                selectionFrame.anchoredPosition3D = new Vector3(fp.x, _frameBaseY + frameComp, depthCenter);
            }
            if (selectionLabel != null)
            {
                if (float.IsNaN(_labelBaseY)) _labelBaseY = selectionLabel.anchoredPosition.y;
                Vector3 lp = selectionLabel.anchoredPosition;
                selectionLabel.anchoredPosition3D = new Vector3(lp.x, _labelBaseY + frameComp, depthCenter);
            }
        }

        void NotifyFocus()
        {
            int f = FocusIndex;
            if (f == _lastFocus) return;
            _lastFocus = f;
            if (selectionName != null && _items != null && f >= 0 && f < _items.Count && _items[f] != null)
                selectionName.text = _items[f].name;
            if (FocusChanged != null) FocusChanged(f);
        }

        int Wrap(int i)
        {
            int n = Count;
            if (n <= 0) return 0;
            int m = i % n;
            return m < 0 ? m + n : m;
        }

        int WrapDelta(int d, int n)
        {
            if (n <= 0) return 0;
            d = d % n;
            if (d > n / 2) d -= n;
            if (d < -n / 2) d += n;
            return d;
        }
    }
}
