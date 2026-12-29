using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>상점 목록의 한 줄. UI_ShopView가 템플릿을 복제해 만든다.</summary>
    public class UI_ShopRow : MonoBehaviour
    {
        public Button button;
        public Image background;
        public Image icon;
        public TextMeshProUGUI nameText;
        public TextMeshProUGUI priceText;
    }
}
