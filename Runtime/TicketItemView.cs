using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Tan.UI
{
    /// <summary>票卡 item 的数据（界面里所有可见内容都由它驱动，item 本身只是一份模板）。</summary>
    [System.Serializable]
    public class TicketItemData
    {
        public Sprite icon;               // 图标底（烘焙图）
        public string title = "日票";      // 标题
        public string ribbonText = "1天";  // 右上角丝带文字
        public Color ribbonColor = Color.white;
        public string tagText = "仅萌鱼抓抓乐有效";
        public string price = "58888";
        public bool priceInteractable = true;   // false = 购买按钮灰态
    }

    /// <summary>
    /// 票卡 item 视图：按约定名字找子节点并套数据。
    /// 约定的子节点名：IconArea / Title / Ribbon / RibbonText / TagText / PriceText / Bean
    /// </summary>
    public class TicketItemView : MonoBehaviour
    {
        public Image icon;
        public TMP_Text title;
        public Image ribbon;
        public TMP_Text ribbonText;
        public TMP_Text tagText;
        public TMP_Text price;
        public Button priceButton;
        public TicketPriceTag priceTag;

        void Awake()
        {
            AutoBind();
        }

        /// <summary>按名字自动收集引用（找不到就留空，不报错）。</summary>
        public void AutoBind()
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name;
                if (icon == null && n == "IconArea") icon = all[i].GetComponent<Image>();
                else if (ribbon == null && n == "Ribbon") ribbon = all[i].GetComponent<Image>();
                else if (ribbonText == null && n == "RibbonText") ribbonText = all[i].GetComponent<TMP_Text>();
                else if (tagText == null && n == "TagText") tagText = all[i].GetComponent<TMP_Text>();
                else if (title == null && n == "Title") title = all[i].GetComponent<TMP_Text>();
                else if (price == null && n == "PriceText") price = all[i].GetComponent<TMP_Text>();
            }
            if (priceButton == null) priceButton = GetComponentInChildren<Button>(true);
            if (priceTag == null) priceTag = GetComponentInChildren<TicketPriceTag>(true);
        }

        public void Bind(TicketItemData data)
        {
            if (data == null) return;
            if (icon != null && data.icon != null) icon.sprite = data.icon;
            if (title != null) title.text = data.title;
            if (ribbonText != null) ribbonText.text = data.ribbonText;
            if (ribbon != null) ribbon.color = data.ribbonColor;
            if (tagText != null) tagText.text = data.tagText;
            if (price != null) price.text = data.price;
            if (priceButton != null) priceButton.interactable = data.priceInteractable;
            if (priceTag != null) priceTag.Apply();
        }
    }
}
