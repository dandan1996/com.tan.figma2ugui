using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Tan.UI
{
    /// <summary>
    /// 游戏切换标签组（左侧 / 右侧的竖排导航条）。
    ///
    /// 结构约定（每个 tab 一个 item，由 FigmaSceneAssembler.BuildNav 自动生成）：
    ///   NavTabs
    ///     Tab_0_萌鱼抓抓乐        ← Image(alpha=0) + Button，只当点击区用
    ///       Highlight            ← 高亮底板 + 箭头装饰，仅当前选中时 SetActive(true)
    ///       Label                ← TMP 文案，选中 selectedColor / 其余 normalColor
    ///     Tab_1_赶海夹夹乐
    ///     Tab_2_敬请期待         ← disabled，不挂 Button，永远没有高亮
    ///
    /// 切换是「整组显隐」，没有位移动画：一次只亮一块底板，点谁亮谁。
    /// 注意：Button 的点击回调在 Awake 里绑，不能靠拼装时 AddListener ——
    /// 运行时监听不会被序列化进场景，重新打开场景后点击就没反应了。
    /// </summary>
    [DisallowMultipleComponent]
    public class FigmaNavTabGroup : MonoBehaviour
    {
        [Serializable]
        public class Tab
        {
            [Tooltip("标签标识，仅用于排查")]
            public string id;
            [Tooltip("高亮组（底板 + 箭头装饰），选中时显示；不给就没有高亮")]
            public GameObject highlight;
            [Tooltip("文案节点，选中 / 未选中改颜色")]
            public TMP_Text label;
            [Tooltip("点击这个标签的 Button（挂在存放 Highlight 的那个槽位上）；留空则 Awake 时从父级自动找")]
            public Button button;
            [Tooltip("禁用：不参与点击，永远按未选中显示")]
            public bool disabled;
        }

        [Tooltip("按顺序排列的标签（索引 = 槽位）")]
        public Tab[] tabs;

        [Tooltip("初始化时选中哪个槽位")]
        public int defaultIndex;

        [Tooltip("选中态文案颜色")]
        public Color selectedColor = new Color(1f, 1f, 1f, 0.655f);

        [Tooltip("未选中态文案颜色")]
        public Color normalColor = new Color(0.447f, 0.745f, 0.745f, 1f);

        [Tooltip("切换后广播：参数是新选中的槽位")]
        public UnityEvent<int> onChanged;

        int _current = -1;
        bool _wired;

        /// <summary>当前选中的槽位（-1 = 还没初始化）。</summary>
        public int Current { get { return _current; } }

        void Awake()
        {
            WireButtons();
            // 编辑器里拼装时已经调用过 Select，这里兜底：运行时若还是 -1 就按默认值刷一次
            if (_current < 0) Select(defaultIndex);
        }

        /// <summary>把每个 tab 的 Button 点击接到 OnTabClicked。只在运行时做（监听不进序列化）。</summary>
        void WireButtons()
        {
            if (_wired || tabs == null) return;
            _wired = true;

            for (int i = 0; i < tabs.Length; i++)
            {
                Tab t = tabs[i];
                if (t == null || t.disabled) continue;

                if (t.button == null && t.highlight != null && t.highlight.transform.parent != null)
                    t.button = t.highlight.transform.parent.GetComponent<Button>();
                if (t.button == null && t.label != null && t.label.transform.parent != null)
                    t.button = t.label.transform.parent.GetComponent<Button>();
                if (t.button == null)
                {
                    Debug.LogWarning("[FigmaNavTabGroup] 槽位 " + i + "（" + t.id + "）没找到 Button，点了没反应", this);
                    continue;
                }

                int idx = i;
                t.button.onClick.AddListener(delegate { OnTabClicked(idx); });
            }
        }

        /// <summary>Button 的点击入口（按槽位索引绑定）。</summary>
        public void OnTabClicked(int index)
        {
            Select(index);
        }

        /// <summary>切到某个槽位。禁用 / 越界 / 原地不动都不会触发 onChanged。</summary>
        public void Select(int index)
        {
            if (tabs == null || tabs.Length == 0) return;
            if (index < 0 || index >= tabs.Length)
            {
                Debug.LogWarning("[FigmaNavTabGroup] 槽位越界: " + index + " / " + tabs.Length, this);
                return;
            }
            if (tabs[index] != null && tabs[index].disabled) return;
            if (index == _current) return;

            _current = index;
            Apply();

            if (onChanged != null) onChanged.Invoke(index);
        }

        /// <summary>不改选中，只把当前状态重新刷到界面上（颜色 / 显隐）。</summary>
        public void Refresh()
        {
            if (_current < 0) _current = Mathf.Clamp(defaultIndex, 0, Mathf.Max(0, (tabs == null ? 0 : tabs.Length) - 1));
            Apply();
        }

        void Apply()
        {
            if (tabs == null) return;
            for (int i = 0; i < tabs.Length; i++)
            {
                Tab t = tabs[i];
                if (t == null) continue;

                bool on = (i == _current) && !t.disabled;
                if (t.highlight != null && t.highlight.activeSelf != on) t.highlight.SetActive(on);
                if (t.label != null) t.label.color = on ? selectedColor : normalColor;
            }
        }
    }
}
