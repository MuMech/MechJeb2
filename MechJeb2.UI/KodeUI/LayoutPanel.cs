using UnityEngine;
using UnityEngine.UI;

namespace KodeUI
{
    public class LayoutPanel : Layout
    {
        private Image backGround;

        public Image BackGround
        {
            get { return backGround; }
        }

        public override void CreateUI()
        {
            base.CreateUI();

            Anchor(AnchorPresets.StretchAll).Pivot(PivotPresets.TopLeft);
            
            rectTransform.anchoredPosition = Vector2.zero;
            
            // off until something gives it a sprite (Background, or the caller through BackGround)
            backGround = gameObject.AddComponent<Image>();
            backGround.enabled = false;
        }

        public LayoutPanel Background(Sprite sprite, Image.Type type =  Image.Type.Simple)
        {
            backGround.sprite = sprite;
            backGround.type = type;
            backGround.enabled = sprite != null;
            return this;
        }

        public LayoutPanel Background(string image)
        {
            ImageLoader.SetupImage(backGround,image);
            backGround.enabled = backGround.sprite != null;
            return this;
        }

        public LayoutPanel BackgroundColor(Color color)
        {
            backGround.color = color;
            return this;
        }


    }
}
