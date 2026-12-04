// 手機/平板的文字輸入（名字、IP）。
// 為什麼需要這個檔案：
//   IMGUI 的 GUI.TextField 在 Android 上只會拿到焦點、不會叫出螢幕鍵盤，
//   玩家點名字欄位看到游標在閃，卻一個字都打不出來（注音、拼音、英文都一樣）。
//   桌機版沒這個問題（實測注音組字 + Enter 提交可以進欄位），所以只在手持裝置走系統鍵盤。
//   TouchScreenKeyboard 由作業系統負責組字與提交，中文一定打得出來。
//
// 開發驗證：桌機加 -forcetouch 會走同一條路，但用硬體鍵盤打字（模擬編輯），
//   方便在没有手機的情況下驗證欄位、頂部「編輯中」橫幅與完成/取消。
using UnityEngine;

namespace Profiteer
{
    public static class TouchEdit
    {
        private static TouchScreenKeyboard _kbd;
        private static string _key;            // 正在編輯哪個欄位（"p_name" / "p_ip"）
        private static string _value = "";     // 目前內容
        private static int _maxLen = 32;
        private static string _closedKey;      // 剛關閉、還沒被誰讀走的欄位
        private static string _closedValue = "";
        private static bool _cancelled;
        private static bool _fake;             // 開發模式：用硬體鍵盤模擬系統鍵盤

        /// <summary>開發用：-forcetouch 讓桌機也走手機那條路（硬體鍵盤模擬）。</summary>
        public static bool ForceMobile;

        /// <summary>只有手持裝置（Android / iOS）才走系統鍵盤。</summary>
        public static bool Supported
        {
            get { return ForceMobile || (Application.isMobilePlatform && TouchScreenKeyboard.isSupported); }
        }

        public static bool EditingAny { get { return _kbd != null || _fake; } }
        public static bool Editing(string key) { return EditingAny && _key == key; }
        public static string EditingKey { get { return EditingAny ? _key : null; } }
        public static string Value { get { return _value ?? ""; } }

        /// <summary>還沒被讀走的「剛關閉」事件（讀一次就清掉）。</summary>
        public static bool ConsumeClosed(string key, out string value)
        {
            value = null;
            if (_closedKey != key) return false;
            value = _cancelled ? null : _closedValue;
            _closedKey = null;
            _closedValue = "";
            return true;
        }

        public static void Open(string key, string value, string hint, int maxLen, bool numeric)
        {
            Close(true);
            _key = key;
            _value = value ?? "";
            _maxLen = Mathf.Max(1, maxLen);

            if (ForceMobile)
            {
                // 開發驗證用：不碰 TouchScreenKeyboard，直接用硬體鍵盤模擬
                _fake = true;
                return;
            }

            _kbd = TouchScreenKeyboard.Open(
                _value,
                numeric ? TouchScreenKeyboardType.NumbersAndPunctuation : TouchScreenKeyboardType.Default,
                false,   // autocorrection
                false,   // multiline
                false,   // secure
                false,   // alert
                hint ?? "",
                _maxLen);
            if (_kbd == null)
            {
                // 這台裝置叫不出鍵盤：告訴玩家改用「點名字」的方式，不要讓他就卡在這裡
                _key = null;
                Ui.Toast(Loc.Get("no_keyboard"));
            }
        }

        /// <summary>關掉鍵盤。cancel = true 表示這次編輯不算數。</summary>
        public static void Close(bool cancel)
        {
            if (_kbd != null)
            {
                string final = _value;
                try
                {
                    if (!string.IsNullOrEmpty(_kbd.text)) final = _kbd.text;
                    _kbd.active = false;
                }
                catch { }
                _closedKey = _key;
                _closedValue = final;
                _cancelled = cancel;
            }
            else if (_fake && _key != null)
            {
                _closedKey = _key;
                _closedValue = _value;
                _cancelled = cancel;
            }
            _fake = false;
            _kbd = null;
            _key = null;
        }

        /// <summary>每幀呼叫：同步內容、處理「完成／取消」。</summary>
        public static void Poll()
        {
            if (_fake)
            {
                PollFake();
                return;
            }
            if (_kbd == null) return;

            string t = null;
            try { t = _kbd.text; } catch { }
            if (t != null) _value = t;

            bool done = false, cancelled = false;
            try
            {
                if (_kbd.status == TouchScreenKeyboard.Status.Done) done = true;
                else if (_kbd.status == TouchScreenKeyboard.Status.Canceled) { done = true; cancelled = true; }
                else if (!_kbd.active) done = true;
            }
            catch { done = true; }

            if (done) Close(cancelled);
        }

        /// <summary>開發模式：把硬體鍵盤的字元收進來（正式版走不到這裡）。</summary>
        private static void PollFake()
        {
            var e = Event.current;
            if (e == null) return;
            if (e.type != EventType.KeyDown) return;

            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Close(false); e.Use(); return; }
            if (e.keyCode == KeyCode.Escape) { Close(true); e.Use(); return; }
            if (e.keyCode == KeyCode.Backspace)
            {
                if (_value.Length > 0) _value = _value.Substring(0, _value.Length - 1);
                e.Use();
                return;
            }
            char c = e.character;
            if (c != '\0' && !char.IsControl(c) && _value.Length < _maxLen) _value += c;
        }
    }
}
