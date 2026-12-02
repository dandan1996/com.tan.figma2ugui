using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Tan.UI
{
    /// <summary>游戏列表单项数据。</summary>
    [System.Serializable]
    public class GameItemData
    {
        public Sprite icon;          // 游戏图标
        public string name = "游戏名";  // 选中黄条上显示的名字
        public bool hasUpdate;       // 右上角「有更新」角标
    }

    /// <summary>
    /// 游戏列表 item 视图：图标 + 名称 + 「有更新」角标。
    /// 约定子节点名：Icon / Name / Badge
    /// </summary>
    public class GameItemView : MonoBehaviour
    {
        public Image icon;
        public TMP_Text nameText;
        public GameObject badge;
        [Tooltip("选中框（item 子节点，默认隐藏）")]
        public GameObject selectionFrame;
        [Tooltip("选中标签：黄条+名字+星标（item 子节点，默认隐藏）")]
        public GameObject selectionLabel;

        void Awake() { AutoBind(); }

        public void AutoBind()
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            if (icon == null || nameText == null || badge == null || selectionFrame == null || selectionLabel == null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    string n = all[i].name;
                    if (icon == null && n == "Icon") icon = all[i].GetComponent<Image>();
                    else if (nameText == null && n == "Name") nameText = all[i].GetComponent<TMP_Text>();
                    else if (badge == null && n == "Badge") badge = all[i].gameObject;
                    else if (selectionFrame == null && n == "SelectionFrame") selectionFrame = all[i].gameObject;
                    else if (selectionLabel == null && n == "Label") selectionLabel = all[i].gameObject;
                }
            }
        }

        /// <summary>选中/取消：显示/隐藏选中框与黄条标签。</summary>
        public void SetSelected(bool on)
        {
            if (selectionFrame != null && selectionFrame.activeSelf != on) selectionFrame.SetActive(on);
            if (selectionLabel != null && selectionLabel.activeSelf != on) selectionLabel.SetActive(on);
        }

        public void Bind(GameItemData data)
        {
            if (data == null) return;
            if (icon != null && data.icon != null) icon.sprite = data.icon;
            if (nameText != null) nameText.text = data.name;
            if (badge != null && badge.activeSelf != data.hasUpdate) badge.SetActive(data.hasUpdate);
        }
    }
}
