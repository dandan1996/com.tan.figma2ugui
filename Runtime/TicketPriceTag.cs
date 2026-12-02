using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Tan.UI
{
    /// <summary>
    /// 价格标签：价格文本（TMP）+ 元豆图标（文本子节点，锚在文本右侧）。
    /// 两者作为一个整体在按钮底图上水平居中——文本宽度变化时元豆跟着走，整体仍居中。
    ///
    /// 可用/禁用两套美术：底图、元豆、价格文字颜色各自成对，按 Button.interactable 切换。
    /// （设计稿里灰态有独立的 bar + 灰色价格 + 灰色元豆，所以不能只靠 ColorTint 压暗。）
    ///
    /// 结构（由 FigmaSceneAssembler 生成）：
    ///   PriceButton          Image(底图) + Button + 本组件
    ///   ├─ anniu1 2          Image(底图本身，切 normalArt / disableArt)
    ///   └─ PriceText         TMP
    ///       └─ Bean          Image(元豆)，anchor 右侧中点
    /// </summary>
    [ExecuteAlways]
    public class TicketPriceTag : MonoBehaviour
    {
        [Header("引用")]
        public TMP_Text priceText;
        public RectTransform bean;

        [Header("排版")]
        [Tooltip("文本与元豆之间的间距")]
        public float gap = 2f;
        [Tooltip("元豆图标边长（设计像素）")]
        public float beanSize = 15.2f;
        [Tooltip("把「文本 + 元豆」整体在父节点里水平居中")]
        public bool centerAsGroup = true;

        [Header("美术（可用 / 灰置）")]
        public Sprite normalArt;
        public Sprite disableArt;
        public Sprite beanNormal;
        public Sprite beanDisabled;
        public Color textNormal = new Color(1f, 1f, 1f, 1f);
        public Color textDisabled = new Color(0.31f, 0.31f, 0.31f, 1f);

        Image _bar;
        Image _beanImg;
        Button _btn;
        RectTransform _rt;

        void OnEnable() { Apply(); }

        void LateUpdate() { Apply(); }

        /// <summary>按交互状态切美术，并按当前文本宽度重排（元豆贴右、整体居中）。</summary>
        public void Apply()
        {
            if (_rt == null) _rt = (RectTransform)transform;
            if (_btn == null) _btn = GetComponent<Button>();
            if (_bar == null) _bar = transform.childCount > 0 ? transform.GetChild(0).GetComponent<Image>() : GetComponent<Image>();
            if (_beanImg == null && bean != null) _beanImg = bean.GetComponent<Image>();

            bool on = _btn == null || _btn.interactable;

            if (_bar != null)
            {
                Sprite want = on ? normalArt : disableArt;
                if (want != null && _bar.sprite != want) _bar.sprite = want;
            }
            if (_beanImg != null)
            {
                Sprite wantBean = on ? beanNormal : beanDisabled;
                if (wantBean != null && _beanImg.sprite != wantBean) _beanImg.sprite = wantBean;
            }
            if (priceText != null)
            {
                Color wantColor = on ? textNormal : textDisabled;
                if (priceText.color != wantColor) priceText.color = wantColor;
            }

            if (priceText == null) return;

            RectTransform trt = priceText.rectTransform;
            // 用 GetPreferredValues 直接算文本宽度：不依赖 Canvas 布局时机（ContentSizeFitter 在
            // 编辑器/首帧里滞后一两帧，直接用测量值更稳），再把矩形宽度同步过去。
            float textW = priceText.GetPreferredValues(priceText.text).x;
            if (float.IsNaN(textW) || textW <= 0.01f) textW = trt.rect.width;
            Vector2 size = trt.sizeDelta;
            if (Mathf.Abs(size.x - textW) > 0.01f) trt.sizeDelta = new Vector2(textW, size.y);

            if (bean != null)
            {
                bean.anchorMin = new Vector2(1f, 0.5f);
                bean.anchorMax = new Vector2(1f, 0.5f);
                bean.pivot = new Vector2(0.5f, 0.5f);
                bean.sizeDelta = new Vector2(beanSize, beanSize);
                bean.anchoredPosition = new Vector2(gap + beanSize * 0.5f, 0f);
            }

            if (centerAsGroup)
            {
                float extra = bean != null ? gap + beanSize : 0f;
                Vector2 p = trt.anchoredPosition;
                p.x = -extra * 0.5f;
                trt.anchoredPosition = p;
            }
        }
    }
}
