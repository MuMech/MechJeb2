using System;
using UnityEngine;

// KodeUI: MechJeb's own element and layout layer, maintained in MechJeb2 with no upstream sync (it started from
// https://github.com/sarbian/KodeUI; PORTING.md, "Building"). It creates uGUI elements from code, lays them out, and loads
// sprites and images; it writes no look. KodeKit, built on it, owns every widget with behaviour and every look.
namespace KodeUI
{
    public class UIKit
    {
        public static T CreateUI<T>(RectTransform rectTransform, string id) where T : UIObject
        {
            var childObj = new GameObject(id, typeof(RectTransform));
            childObj.layer = rectTransform.gameObject.layer;
            // local scale 1, not the inverse of the parent's scale: an object added to a scaled window draws at its size
            childObj.transform.SetParent(rectTransform, false);
            RectTransform rect = childObj.GetComponent<RectTransform>();
            T child = childObj.AddComponent<T>();

            rect.anchoredPosition3D = Vector3.zero;

            child.CreateUI();
            return child;
        }

        public interface IListObject
        {
            int Count { get; }
            RectTransform RectTransform { get; }
            void Create (int index);
            void Update (GameObject obj, int index);
        }

        public static void UpdateListContent(IListObject listObject)
        {
            var listRect = listObject.RectTransform;
            int childCount = listRect.childCount;
            int childIndex = 0;
            int itemCount = listObject.Count;
            int itemIndex = 0;

            while (childIndex < childCount && itemIndex < itemCount) {
                var go = listRect.GetChild(childIndex++).gameObject;
                listObject.Update (go, itemIndex++);
            }
            while (childIndex < childCount) {
                var go = listRect.GetChild(childIndex++).gameObject;
                UnityEngine.Object.Destroy(go);
            }
            while (itemIndex < itemCount) {
                listObject.Create (itemIndex++);
            }
        }
    }
}
