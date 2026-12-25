using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LmpClient.Base
{
    /// <summary>
    /// A click or the mouse wheel on one of LMP's windows does not reach what is behind it. Unity draws these windows without its UI, so KSP
    /// would press the button below them, open a building or pick up a part. KSP asks before all of that whether the mouse is over its UI,
    /// so something invisible lies on top of it while the mouse is over a window. The keys stay as they are.
    /// </summary>
    internal static class ClickShield
    {
        private static GraphicRaycaster _shield;

        public static void Update()
        {
            // Who drags something of KSP over a window goes on with it.
            if (Enumerable.Range(0, 3).Any(button => Input.GetMouseButton(button) && !Input.GetMouseButtonDown(button))) return;

            var isOver = OpenWindows.MouseIsOver;
            if (_shield == null)
            {
                if (!isOver) return;
                _shield = Create();
            }

            if (_shield.enabled != isOver) _shield.enabled = isOver;
        }

        private static GraphicRaycaster Create()
        {
            var shield = new GameObject("LMP_ClickShield", typeof(Canvas), typeof(GraphicRaycaster));
            Object.DontDestroyOnLoad(shield);
            var canvas = shield.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;

            var image = new GameObject("Shield", typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(shield.transform, false);
            image.color = Color.clear;
            image.canvasRenderer.cullTransparentMesh = true;
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.sizeDelta = Vector2.zero;
            return shield.GetComponent<GraphicRaycaster>();
        }
    }
}
