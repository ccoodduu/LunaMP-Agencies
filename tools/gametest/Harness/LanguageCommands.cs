using HarmonyLib;
using LmpClient;
using LmpClient.Localization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// The texts of LMP in another language, and whether a window has room for them. By reflection, so the harness also builds against
    /// plain LunaMultiplayer.
    /// </summary>
    internal static class LanguageCommands
    {
        private static readonly HashSet<string> CutOff = new HashSet<string>();
        private static bool _looks;
        private static int _texts;

        public static object Run(string[] args)
        {
            switch (args[0])
            {
                case "load": // a language
                    LocalizationContainer.LoadLanguage(args[1]);
                    return null;
                case "text": // the class and the name
                    return Text(args[1], args[2]);
                case "choose": // a window without "LmpClient.Windows", a static field and its value
                    var field = AccessTools.Field(AccessTools.TypeByName("LmpClient.Windows." + args[1]), args[2]);
                    field.SetValue(null, field.FieldType == typeof(Guid) ? new Guid(args[3]) : Convert.ChangeType(args[3], field.FieldType));
                    return null;
                case "say": // on the screen: the class, the name and what is filled in
                    LunaScreenMsg.PostScreenMessage(string.Format(Text(args[1], args[2]), args.Skip(3).ToArray<object>()), 15, ScreenMessageStyle.UPPER_CENTER);
                    return null;
                case "width": // of a text in a button and in a label
                    var skin = (GUISkin)AccessTools.Field(AccessTools.TypeByName("LmpClient.Base.StyleLibrary"), "Skin").GetValue(null);
                    return new[] { skin.button, skin.label }.Select(style => style.CalcSize(new GUIContent(Text(args[1], args[2]))).x).ToArray();
                case "font": // Unity's own skin writes in Arial, which Wine does not have
                    var font = AccessTools.Property(typeof(GUISkin), "font");
                    var library = AccessTools.TypeByName("LmpClient.Base.StyleLibrary");
                    font.SetValue(AccessTools.Field(library, "DefaultSkin").GetValue(null), font.GetValue(AccessTools.Field(library, "Skin").GetValue(null), null), null);
                    return null;
                case "picture": // only of this window, and what has no room in it
                    MainSystem.Singleton.StartCoroutine(TakePicture(args[1], args[2]));
                    return null;
                case "cutoff":
                    return new Dictionary<string, object> { ["texts"] = _texts, ["cutOff"] = CutOff.OrderBy(t => t).ToList() };
                default:
                    throw new ArgumentException(args[0]);
            }
        }

        private static string Text(string type, string name)
        {
            var texts = AccessTools.Field(typeof(LocalizationContainer), type).GetValue(null);
            return (string)AccessTools.Property(texts.GetType(), name).GetValue(texts, null);
        }

        private static IEnumerator TakePicture(string name, string window)
        {
            CutOff.Clear();
            _texts = 0;
            var interval = UnityEngine.Rendering.OnDemandRendering.renderFrameInterval;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            yield return null;
            yield return new WaitForEndOfFrame();
            _looks = true;
            yield return new WaitForEndOfFrame();
            _looks = false;
            var type = AccessTools.TypeByName("LmpClient.Windows." + window);
            var place = (Rect)AccessTools.Field(type, "WindowRect").GetValue(AccessTools.Property(type, "Singleton").GetValue(null, null));
            var left = Mathf.Clamp((int)place.x, 0, Screen.width - 1);
            var bottom = Mathf.Clamp((int)(Screen.height - place.yMax), 0, Screen.height - 1);
            var image = new Texture2D(Math.Min((int)place.width, Screen.width - left), Math.Min((int)place.height, Screen.height - bottom), TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(left, bottom, image.width, image.height), 0, 0);
            image.Apply();
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
            File.WriteAllBytes(Path.Combine(KSPUtil.ApplicationRootPath, "harness", name + ".jpg"), image.EncodeToJPG(60));
            UnityEngine.Object.Destroy(image);
        }

        /// <summary>
        /// Every label and button ends here.
        /// </summary>
        [HarmonyPatch]
        private static class FindTextWithoutRoom
        {
            private static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(GUIStyle)).Single(m => m.Name == "Draw" && m.GetParameters().Length == 7);

            private static void Prefix(GUIStyle __instance, Rect position, GUIContent content)
            {
                if (!_looks || string.IsNullOrEmpty(content.text) || content.image) return;
                _texts++;
                var fits = __instance.wordWrap ? __instance.CalcHeight(content, position.width) <= position.height + 1 : __instance.CalcSize(content).x <= position.width + 1;
                if (!fits) CutOff.Add(content.text);
            }
        }
    }
}
