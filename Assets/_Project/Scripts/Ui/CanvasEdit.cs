// Canvas 版文字輸入（名字 / IP）—— 這一層只負責「收鍵盤」，長相還是由 IMGUI 畫。
//
// 為什麼要換掉 IMGUI 的 GUI.TextField（v2.5，使用者回報「名字還是改不到」）：
//   1) IMGUI 不吃 IME 組字。注音／拼音打到一半的字元進不了欄位，
//      玩家只看到游標在閃、一個字都打不出來。而 IP 只需要數字、完全不必用 IME，
//      所以出現「IP 打得進去、名字打不進去」這種看起來很莫名的現象——真因就是 IME。
//   2) uGUI 的 InputField 走 Input.compositionString（桌機 IME 正常），
//      手機端它自己會開系統鍵盤（InputField.ActivateInputFieldInternal → TouchScreenKeyboard），
//      一條程式碼同時把桌機與手機兩邊都解掉。
//   ※ 前置條件：ProjectSettings 的 activeInputHandler 必須是 2（Both，v2.5 已改）。
//      原本是 1（只用新版 Input System），新版模式下舊版 Input.compositionString /
//      imeCompositionMode 會被停用，InputField 就收不到注音/拼音的組字 → 一樣打不進去。
//
// 分工（很重要，別改回去）：
//   Canvas 只放一個「完全透明」的 InputField，蓋在 IMGUI 欄位的同一個位置上收字；
//   顯示仍然是原本那條 IMGUI 標籤。這樣不管 IMGUI 與 Canvas 誰先畫，
//   玩家看到的都還是原本驗過的那個長相（透明層畫在上面或下面都看不出來），
//   也就不必去猜 Unity 的 IMGUI／Overlay Canvas 先後順序。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Profiteer
{
    public static class CanvasEdit
    {
        private class Slot
        {
            public string key;
            public GameObject go;
            public RectTransform rt;
            public InputField field;
            public string synced = "";   // 上一次寫進欄位的內容（用來分辨「是誰改的」）
            public bool used;            // 這一幀有沒有要顯示
        }

        private static GameObject _host;
        private static Canvas _canvas;
        private static readonly Dictionary<string, Slot> _slots = new Dictionary<string, Slot>();
        private static bool _failed;

        /// <summary>
        /// Canvas 這一層現在能不能用。一旦初始化或收字過程出錯就變 false，
        /// 呼叫端（UiGame.DrawEditField）會退回原本的 IMGUI 文字欄位 ——
        /// 寧可打不出中文，也不能讓整個大廳的 OnGUI 每幀丟例外變成黑畫面。
        /// </summary>
        public static bool Ok { get { return !_failed; } }

        /// <summary>true 表示這一幀不要出現任何輸入欄（例如說明／選單浮層蓋在上面）。</summary>
        public static bool Hidden;

        /// <summary>這個欄位現在是不是正在打字（IMGUI 那邊靠它決定要不要亮金框）。</summary>
        public static bool IsFocused(string key)
        {
            if (_failed) return false;
            Slot s;
            return _slots.TryGetValue(key, out s) && s.field != null && s.go != null
                   && s.go.activeSelf && s.field.isFocused;
        }

        /// <summary>
        /// 放一個輸入欄在 IMGUI 座標 imguiRect 的位置上。
        /// 回傳 true 表示內容有變。value 會直接被改寫（呼叫端可再 Sanitize）。
        /// </summary>
        public static bool Field(Rect imguiRect, string key, ref string value, int maxLen, bool numeric)
        {
            if (_failed || Hidden) return false;
            try
            {
                return FieldInner(imguiRect, key, ref value, maxLen, numeric);
            }
            catch (System.Exception e)
            {
                _failed = true;
                Debug.LogError("[CanvasEdit] 文字輸入層失效，退回 IMGUI 欄位：" + e);
                return false;
            }
        }

        private static bool FieldInner(Rect imguiRect, string key, ref string value, int maxLen, bool numeric)
        {
            EnsureInit();
            Slot s = Get(key);
            s.used = true;
            if (!s.go.activeSelf) s.go.SetActive(true);

            // ---- 位置：IMGUI 虛擬座標 → 螢幕像素 ----
            // Screen Space Overlay 的 Canvas 用「像素、原點在左下」，跟 Ui.ToScreen 對齊。
            Rect sr = Ui.ToScreen(imguiRect);
            var rt = s.rt;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.sizeDelta = new Vector2(Mathf.Max(8f, sr.width), Mathf.Max(8f, sr.height));
            rt.anchoredPosition = new Vector2(sr.x, sr.y);

            InputField f = s.field;
            f.characterLimit = Mathf.Max(1, maxLen);
            f.keyboardType = numeric ? TouchScreenKeyboardType.NumbersAndPunctuation
                                     : TouchScreenKeyboardType.Default;

            string cur = value ?? "";
            bool changed = false;

            if (f.isFocused)
            {
                string t = f.text ?? "";
                if (t != s.synced)
                {
                    // 玩家打的字（IME 提交、手機系統鍵盤都算）→ 交給呼叫端
                    value = t;
                    s.synced = t;
                    changed = true;
                }
                else if (cur != t)
                {
                    // 呼叫端把它改掉了（例如 Sanitize 砍掉不合法字元）→ 推回欄位
                    f.text = cur;
                    s.synced = cur;
                }
            }
            else
            {
                if (f.text != cur) f.text = cur;
                s.synced = cur;
            }
            return changed;
        }

        /// <summary>每幀最後呼叫一次：這一幀沒被用到的輸入欄就收起來（順便放掉焦點）。</summary>
        public static void EndFrame()
        {
            foreach (var s in _slots.Values)
            {
                if (s.used) { s.used = false; continue; }
                if (s.go == null || !s.go.activeSelf) continue;
                if (s.field != null && s.field.isFocused) s.field.DeactivateInputField();
                s.go.SetActive(false);
            }
            Hidden = false;
        }

        // ================================================================
        //  建立
        // ================================================================
        private static void EnsureInit()
        {
            if (_host != null) return;
            Ui.Init();

            _host = new GameObject("CanvasEdit");
            Object.DontDestroyOnLoad(_host);
            _canvas = _host.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 90;
            _host.AddComponent<GraphicRaycaster>();

            EnsureEventSystem();
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = EventSystem.current;
            if (es == null)
            {
                var found = Object.FindObjectsByType<EventSystem>();
                if (found != null && found.Length > 0) es = found[0];
            }
            if (es == null)
            {
                var go = new GameObject("EventSystem");
                Object.DontDestroyOnLoad(go);
                es = go.AddComponent<EventSystem>();
            }
            if (es.GetComponent<BaseInputModule>() == null)
            {
                // 這個專案原本是「只用新版 Input System」(activeInputHandler = 1)，
                // 但 uGUI 的 InputField 收中文靠的是舊版 Input.compositionString / imeCompositionMode，
                // 新版模式下那兩個 API 會被停用 → 注音/拼音打不進來。
                // 所以 ProjectSettings 已改成 activeInputHandler = 2（Both），
                // 這裡就用最單純、最不會出錯的 StandaloneInputModule（只負責點擊取焦點）。
                es.gameObject.AddComponent<StandaloneInputModule>();
            }
        }

        private static Slot Get(string key)
        {
            Slot s;
            if (_slots.TryGetValue(key, out s) && s.go != null) return s;
            s = Make(key);
            _slots[key] = s;
            return s;
        }

        private static Slot Make(string key)
        {
            var s = new Slot();
            s.key = key;

            var go = new GameObject("edit_" + key, typeof(RectTransform));
            go.transform.SetParent(_canvas.transform, false);
            s.go = go;
            s.rt = (RectTransform)go.transform;

            // 完全透明：長相由 IMGUI 畫，這一層只負責接點擊與收字。
            // 注意 Image 必須是 raycastTarget，不然點下去不會有焦點。
            var img = go.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            img.raycastTarget = true;

            var f = go.AddComponent<InputField>();
            s.field = f;

            var txt = MakeOverlayText(go.transform);
            txt.color = new Color(1f, 1f, 1f, 0f);   // 透明：文字由 IMGUI 顯示
            f.textComponent = txt;
            f.targetGraphic = img;
            f.text = "";
            f.lineType = InputField.LineType.SingleLine;
            f.contentType = InputField.ContentType.Standard;
            // 手機：不要叫 Unity 把系統輸入框藏起來——中文組字要靠那個框才看得到候選字
            f.shouldHideMobileInput = false;
            // uGUI 的游標與選取是「另外畫的」、不吃 Text 的顏色，所以會透出來變成一條黑線。
            // 這一層的東西一律做成看不見，游標由 IMGUI 那邊的「|」負責。
            f.customCaretColor = true;
            f.caretColor = new Color(0f, 0f, 0f, 0f);
            f.selectionColor = new Color(0f, 0f, 0f, 0f);
            return s;
        }

        private static Text MakeOverlayText(Transform parent)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(10f, 4f);
            rt.offsetMax = new Vector2(-10f, -4f);

            var t = go.AddComponent<Text>();
            t.font = Ui.FontAsset;
            t.fontSize = 24;
            t.alignment = TextAnchor.MiddleLeft;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
    }
}
