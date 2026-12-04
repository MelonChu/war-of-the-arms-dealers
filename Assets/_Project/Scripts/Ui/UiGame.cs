// 全部遊戲畫面（大廳 / 對局 / 結算）。純 IMGUI，沒有 prefab、沒有場景物件。
// v2.3 版面通則：先量「可用高度」再分配列高，任何螢幕比例都不壓字、不切邊、不重疊。
//   - 每個區塊的高度都由 FillH / FitRows 算出來，不再有寫死的 74 / 82 / 130。
//   - 字級跟著列高走（Fs），列變矮字就變小，不會衝出格子。
//   - 首局引導與暗標急單各佔「一列」，不再浮在操作台上面遮住按鈕。
using System.Collections.Generic;
using Profiteer.Net;
using Profiteer.Sim;
using UnityEngine;

namespace Profiteer
{
    public class UiGame
    {
        public int Tab;
        public bool HelpOpen;
        public bool MenuOpen;
        public int TutStep;
        public int SelItem = -1;
        public int SelPrice;
        public int PickTargetSkill = -1;
        public int BidInput;
        public int BidEvent = -1;
        public int Page;
        public int PageMkt;
        // v2.5 戰爭市場：選中的國家（0 紅 / 1 藍）與分頁（false 注資 / true 破壞）
        public int WarSide;
        public bool _warPage;
        private bool _fake;

        // v2.7 隱藏個人任務：點自己的頭像 → 展開三張卡的進度
        public bool MissionPanelOpen;

        // v2.4：點急需徽章 → 跳到工坊並把那一列閃 1.5 秒
        private int _hiBp = -1;
        private float _hiUntil;

        public void HighlightBlueprint(int bpId)
        {
            _hiBp = bpId;
            _hiUntil = Time.unscaledTime + 1.5f;
        }
        public string NameInput = "商人";
        public string IpInput = "192.168.1.2";

        private Rect _content;
        private int _myId;
        private int _namePick;
        private string _savedName, _savedIp;
        // 電腦商人的設定（記在 PlayerPrefs，下次開房不用重設）
        private int _aiCount = 1;
        private int _aiLevel = (int)AiSkill.Normal;
        private bool _aiApplied;

        // 想自己取名字就打字；不想打字的（手機、注音卡住、幫小孩設定）就從這裡點一個。
        private static readonly string[] NamePoolZh =
        {
            "軍火大王", "兩頭蛇", "火藥桶", "鐵算盤", "大砲王", "死神批發",
            "走私皇后", "老兵", "奸商", "彈藥販子", "冷槍手", "黃金炸彈"
        };
        private static readonly string[] NamePoolEn =
        {
            "Cannon King", "Two-Faced", "Powder Keg", "Abacus", "Big Bertha", "Grim Dealer",
            "Smuggler Queen", "Old Vet", "Swindler", "Ammo Broker", "Cold Shot", "Gold Bomb"
        };
        private string[] NamePool { get { return Loc.En ? NamePoolEn : NamePoolZh; } }

        /// <summary>讀取上次用的名字與 IP（只讀一次，在 Bootstrap 啟動時呼叫）。</summary>
        public void Boot()
        {
            NameInput = PlayerPrefs.GetString("p_name", NameInput);
            IpInput = PlayerPrefs.GetString("p_ip", IpInput);
            _aiCount = PlayerPrefs.GetInt("p_ai", _aiCount);
            _aiLevel = PlayerPrefs.GetInt("p_ailevel", _aiLevel);
            if (_aiCount < 0) _aiCount = 0;
            if (_aiCount > GameFlow.MaxAi) _aiCount = GameFlow.MaxAi;
            if (_aiLevel < 0 || _aiLevel > 3) _aiLevel = (int)AiSkill.Normal;
            if (string.IsNullOrEmpty(NameInput)) NameInput = "商人";
            if (string.IsNullOrEmpty(IpInput)) IpInput = "192.168.1.2";
            _savedName = NameInput;
            _savedIp = IpInput;
        }

        private void SavePrefs()
        {
            PlayerPrefs.SetString("p_name", NameInput ?? "");
            PlayerPrefs.SetString("p_ip", IpInput ?? "");
            PlayerPrefs.SetInt("p_ai", _aiCount);
            PlayerPrefs.SetInt("p_ailevel", _aiLevel);
            PlayerPrefs.Save();
        }

        /// <summary>名字/欄位內容一律走這裡，擋掉換行、控制字元與過長。</summary>
        private static string Sanitize(string s, bool numeric, int maxLen)
        {
            if (s == null) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length && sb.Length < maxLen; i++)
            {
                char c = s[i];
                if (c == '\n' || c == '\r' || c == '\t') continue;
                if (char.IsControl(c)) continue;
                if (numeric)
                {
                    if ((c >= '0' && c <= '9') || c == '.' || c == ':') sb.Append(c);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>手機的系統鍵盤：每幀同步內容，關閉時把結果吞回欄位。</summary>
        private void PumpInput()
        {
            if (!TouchEdit.Supported) return;
            TouchEdit.Poll();
            string v;
            if (TouchEdit.Editing("p_name")) NameInput = Sanitize(TouchEdit.Value, false, 12);
            else if (TouchEdit.ConsumeClosed("p_name", out v) && v != null) NameInput = Sanitize(v, false, 12);
            if (TouchEdit.Editing("p_ip")) IpInput = Sanitize(TouchEdit.Value, true, 21);
            else if (TouchEdit.ConsumeClosed("p_ip", out v) && v != null) IpInput = Sanitize(v, true, 21);
        }

        /// <summary>編輯中的那條橫幅：鍵盤會蓋住螢幕下半，所以把「你正在打的字」放在最上面。</summary>
        private void DrawEditBanner()
        {
            float h = Ui.Portrait ? 116f : 88f;
            var r = new Rect(0, 0, Ui.VW, h);
            Ui.Rect(r, new Color(0.05f, 0.06f, 0.09f, 0.98f));
            Ui.Border(r, 3f, Ui.Gold);
            bool isName = TouchEdit.EditingKey == "p_name";
            string label = (isName ? Loc.Get("your_name") : Loc.Get("ip_hint"));
            string val = isName ? NameInput : IpInput;
            Ui.Label(new Rect(28, 0, Ui.VW * 0.30f, h), Loc.Get("editing") + "：" + label, 28, Ui.Gold);
            Ui.Label(new Rect(Ui.VW * 0.30f, 0, Ui.VW * 0.44f, h), val + " ▏", 34, Ui.TextCol);
            if (Ui.Button(new Rect(Ui.VW - 268, 12, 240, h - 24), Loc.Get("done"), 1, null, 30))
                TouchEdit.Close(false);
        }

        /// <summary>
        /// 一個可編輯欄位。長相用 IMGUI（已實機驗過），收字交給 Canvas 的 InputField。
        /// v2.5 改這裡的原因：IMGUI 的 GUI.TextField 不吃 IME 組字 —— 中文名字永遠打不進去，
        /// 而 IP 只需要數字、不必用 IME，所以一直是好的（「IP 能打、名字不能打」的真因）。
        /// Canvas 的 InputField 走 Input.compositionString，桌機 IME 正常、手機自動開系統鍵盤。
        /// 回傳 true 表示內容有變。
        /// </summary>
        private bool DrawEditField(Rect r, ref string value, string key, string hint, int maxLen, bool numeric, int fs)
        {
            string before = value ?? "";

            // 保底：Canvas 那一層若初始化／收字出錯，就退回原本的 IMGUI 文字欄位。
            // （寧可打不出中文，也不能讓整個大廳每幀丟例外變黑畫面）
            if (!CanvasEdit.Ok)
            {
                string ctrl = "tf_" + key;
                GUI.SetNextControlName(ctrl);
                if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
                    GUI.FocusControl(ctrl);
                string ov = GUI.TextField(r, value ?? "", maxLen, TextFieldStyle(fs));
                ov = Sanitize(ov, numeric, maxLen);
                bool foc = GUI.GetNameOfFocusedControl() == ctrl;
                Ui.Border(r, foc ? 3f : 1f, foc ? Ui.Gold : new Color(0.30f, 0.34f, 0.42f));
                if (string.IsNullOrEmpty(ov) && !foc)
                    Ui.Label(new Rect(r.x + 18, r.y, r.width - 36, r.height), hint, Mathf.Max(16, fs - 4), Ui.Dim);
                value = ov;
                return (value ?? "") != before;
            }

            // 1) 先收這一幀的字（Canvas 那一層是透明的，只負責接點擊與鍵盤）
            CanvasEdit.Field(r, key, ref value, maxLen, numeric);
            value = Sanitize(value, numeric, maxLen);

            // 2) 長相照舊由 IMGUI 畫，只有「有沒有焦點」跟著 Canvas 走
            bool focused = CanvasEdit.IsFocused(key);
            Ui.Rect(r, focused ? Ui.PanelLight : Ui.Panel);
            Ui.Border(r, focused ? 3f : 2f, focused ? Ui.Gold : Ui.Line);
            bool empty = string.IsNullOrEmpty(value);
            string shown = empty ? hint : value;
            // 有焦點就把游標畫出來（Canvas 那層的文字是透明的，所以游標也要自己畫）
            if (focused) shown = (value ?? "") + (Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f ? "|" : " ");
            Ui.Label(new Rect(r.x + 18, r.y, r.width - 36, r.height), shown, fs,
                     empty && !focused ? Ui.Dim : Ui.TextCol);

            return (value ?? "") != before;
        }

        // ====================================================================
        //  版面計算工具
        // ====================================================================
        /// <summary>把 avail 高度平均切成 rows 列（含 gap），並夾在 min..max 之間。</summary>
        private static float FillH(float avail, int rows, float gap, float min, float max)
        {
            if (rows <= 0) return 0f;
            float h = (avail - gap * (rows - 1)) / rows;
            return Mathf.Clamp(h, min, max);
        }

        /// <summary>avail 高度裡塞得下幾列（至少 1 列）。</summary>
        private static int FitRows(float avail, float rowH, float gap)
        {
            if (rowH <= 1f) return 1;
            return Mathf.Max(1, Mathf.FloorToInt((avail + gap) / (rowH + gap)));
        }

        /// <summary>
        /// 字級跟著格子高度走。CJK 的實際行高 ≈ 字級 × 1.4，所以字級上限鎖在 band / 1.45：
        /// 這樣單行文字一定完整落在自己的格子裡，不會「下半截壓到下面那一行」。
        /// </summary>
        private static int Fs(float band, float k, int lo, int hi)
        {
            int v = Mathf.RoundToInt(band * k);
            int cap = Mathf.FloorToInt(band / 1.45f);
            if (v > cap) v = cap;
            return Mathf.Clamp(v, lo, hi);
        }

        // ====================================================================
        //  入口
        // ====================================================================
        public void Draw(GameFlow f)
        {
            PumpInput();
            // 名字 / IP 一改就記住（下次開遊戲不用重打），房間裡的名字也跟著更新
            if (NameInput != _savedName || IpInput != _savedIp)
            {
                _savedName = NameInput;
                _savedIp = IpInput;
                SavePrefs();
                if (f != null && f.IsHost) f.MyName = NameInput;
            }
            Ui.Rect(new Rect(0, 0, Ui.VW, Ui.VH), Ui.Bg);
            // 全螢幕浮層（說明／選單）蓋上來時，Canvas 那層輸入欄要收起來，
            // 否則它會浮在所有 IMGUI 之上、擋在浮層中間。
            CanvasEdit.Hidden = HelpOpen || MenuOpen;
            switch (f.State)
            {
                case GameFlow.St.Lobby: DrawLobby(f); break;
                case GameFlow.St.Playing: DrawPlaying(f); break;
                case GameFlow.St.Result: DrawResult(f); break;
            }
            if (HelpOpen) DrawHelp(f);
            if (TouchEdit.Supported && TouchEdit.EditingAny) DrawEditBanner();
            CanvasEdit.EndFrame();
        }

        // ====================================================================
        //  大廳
        // ====================================================================
        private void DrawLobby(GameFlow f)
        {
            float w = Mathf.Min(Ui.VW - 80, 900);
            float x = (Ui.VW - w) * 0.5f;
            float y = Ui.VH * 0.07f;

            // 標題（單獨一列，不與任何按鈕重疊）
            Ui.Label(new Rect(x, y, w, 100), Loc.Get("game_title"), Ui.Portrait ? 52 : 62, Ui.Gold, TextAnchor.MiddleCenter);
            y += 116;

            // 工具列
            float tbH = 64;
            if (Ui.Button(new Rect(x, y, 190, tbH), Loc.Get("help"), 0, null, 26)) HelpOpen = true;
            if (Ui.Button(new Rect(x + w - 200, y, 200, tbH), Loc.Get("lang"), 0, null, 26)) Loc.Toggle();
            y += tbH + 24;

            // 名字：可以直接打字，也可以點下面的一個名字（不想打字的人的保底路徑）
            Ui.Label(new Rect(x, y, 175, 64), Loc.Get("your_name"), 28, Ui.Dim);
            DrawEditField(new Rect(x + 180, y, w - 180, 64), ref NameInput, "p_name",
                          Loc.Get("tap_to_type"), 12, false, 28);
            y += 78;

            Ui.Label(new Rect(x, y, w - 250, 44), Loc.Get("name_hint"), 22, Ui.Dim);
            if (Ui.Button(new Rect(x + w - 230, y, 230, 44), Loc.Get("name_shuffle"), 0, null, 22))
            {
                _namePick = (_namePick + 6) % NamePool.Length;
                SfxBank.Play("sfx_click");
            }
            y += 52;

            // 六個名字芯片：兩列三欄（手機也好按）
            {
                float gap = 10f;
                float chipW = (w - gap * 2f) / 3f;
                float needBelow = 150f + 46f + 96f + 50f;   // 開房鈕 / IP 提示 / IP 欄位 / 狀態列
                float chipH = Mathf.Clamp((Ui.VH - y - 24f - needBelow - gap * 2f) / 2f, 44f, 64f);
                for (int rr = 0; rr < 2; rr++)
                {
                    for (int cc = 0; cc < 3; cc++)
                    {
                        string nm = NamePool[(_namePick + rr * 3 + cc) % NamePool.Length];
                        var cr = new Rect(x + cc * (chipW + gap), y + rr * (chipH + gap), chipW, chipH);
                        bool sel = NameInput == nm;
                        if (Ui.Button(cr, nm, sel ? 1 : 0, null, Fs(chipH, 0.62f, 18, 28)))
                        {
                            NameInput = nm;
                            SfxBank.Play("sfx_click");
                        }
                    }
                }
                y += 2f * (chipH + gap);
            }

            if (!f.IsHost && f.Client == null)
            {
                if (Ui.Button(new Rect(x, y, w, 130), Loc.Get("host"), 1, null, 36))
                {
                    TouchEdit.Close(true);
                    if (!f.StartHost(string.IsNullOrEmpty(NameInput) ? "商人" : NameInput))
                        Ui.Toast(Loc.Get("connect_failed"));
                    SfxBank.Play("sfx_click");
                    SavePrefs();
                }
                y += 150;
                Ui.Label(new Rect(x, y, w, 44), Loc.Get("ip_hint"), 24, Ui.Dim);
                y += 46;
                DrawEditField(new Rect(x, y, w - 300, 72), ref IpInput, "p_ip", "192.168.1.2", 21, true, 26);
                if (Ui.Button(new Rect(x + w - 280, y, 280, 72), Loc.Get("join"), 1, null, 30))
                {
                    TouchEdit.Close(true);
                    f.Connect(IpInput.Trim(), string.IsNullOrEmpty(NameInput) ? "商人" : NameInput);
                    SfxBank.Play("sfx_click");
                    SavePrefs();
                }
                y += 96;
                if (!string.IsNullOrEmpty(f.Status)) Ui.Label(new Rect(x, y, w, 50), f.Status, 26, Ui.Red);
                return;
            }

            // 房間內
            if (f.IsHost && f.Server != null)
            {
                Ui.Label(new Rect(x, y, w, 42), Loc.Get("you_are_host"), 24, Ui.Dim);
                y += 44;
                string addr = NetServer.LocalIPv4() + ":" + f.HostPort;
                Ui.Label(new Rect(x, y, w, 52), Loc.Get("your_ip") + addr, 32, Ui.Gold);
                y += 60;
            }
            else if (!string.IsNullOrEmpty(f.Status))
            {
                Ui.Label(new Rect(x, y, w, 50), f.Status, 28, Ui.Dim);
                y += 56;
            }

            Ui.Label(new Rect(x, y, w, 42), Loc.Get("players_in_room"), 26, Ui.Dim);
            y += 48;

            // ---- 底部固定區（v2.5.1 修正）----
            // 舊版：「開始戰爭」接在玩家清單下面往下累加，每多一人多 88px。
            //   橫式 1920x1080 實測：1 人 923 / 2 人 1011 / 3 人 1099（切掉）/ 4 人 1187（整顆看不到），
            //   而一局最多 4 人（NetServer.MaxPlayers）→ 也就是「人一多就按不到開始」。
            // 現在：按鈕與提示一律釘在螢幕底部，玩家清單只吃「上方已用到按鈕之間」的剩餘高度；
            //   橫式 3 人以上自動排成兩欄，所以 4 人也一定塞得下，任何比例都不會被推出畫面。
            float gapB = 18f;
            float btnH = Mathf.Clamp(Ui.VH * 0.105f, 96f, 120f);
            // v2.6：原本這裡只是一行「一個人也可以先按開始練習」的提示；
            // 現在同一塊高度改成「電腦商人 −／＋ 與難度」控制列（電腦商人數 0 時，
            // 中間那行字就退回原本的單人練習提示）。
            float hintH = Mathf.Clamp(Ui.VH * 0.062f, 52f, 66f);
            float bottomH = f.IsHost ? btnH + gapB + hintH : 64f;
            float bottomTop = Ui.VH - 30f - bottomH;

            int n = (f.Lobby != null && f.Lobby.names != null) ? f.Lobby.names.Length : 0;
            int cols = (!Ui.Portrait && n > 2) ? 2 : 1;
            float rowGap = 10f;
            float listAvail = Mathf.Max(60f, bottomTop - gapB - y);
            int maxRows = Mathf.Max(1, FitRows(listAvail, 44f, rowGap));
            int rows = Mathf.Max(1, Mathf.CeilToInt(n / (float)cols));
            bool listCut = rows > maxRows;
            if (listCut) rows = maxRows;          // 只有未來把 MaxPlayers 調超過 4 才會發生
            float rowH = FillH(listAvail, rows, rowGap, 44f, Mathf.Clamp(Ui.VH * 0.09f, 56f, 110f));
            float colW = (w - (cols - 1) * rowGap) / cols;
            int shown = Mathf.Min(n, rows * cols);

            for (int i = 0; i < shown; i++)
            {
                int rr = i / cols, cc = i % cols;
                var r = new Rect(x + cc * (colW + rowGap), y + rr * (rowH + rowGap), colW, rowH);
                Ui.PanelBox(r, i == 0 ? Ui.PanelLight : Ui.Panel);
                string nm = f.Lobby.names[i];
                if (listCut && i == shown - 1) nm = "… +" + (n - shown + 1);
                Ui.Label(new Rect(r.x + 20, r.y, 84, r.height), (i + 1).ToString(), Fs(rowH, 0.52f, 20, 30), Ui.Gold);
                Ui.Label(new Rect(r.x + 100, r.y, r.width - 120, r.height), nm,
                         Fs(rowH, 0.55f, 18, cols > 1 ? 26 : 28));
            }

            // ---- 底部固定區 ----
            y = bottomTop;
            if (f.IsHost)
            {
                if (Ui.Button(new Rect(x, y, w, btnH), Loc.Get("start_match"), 1, null, Fs(btnH, 0.42f, 28, 38)))
                {
                    TouchEdit.Close(true);
                    f.MyName = string.IsNullOrEmpty(NameInput) ? "商人" : NameInput;
                    f.StartMatch();
                    SfxBank.Play("sfx_phase");
                }
                // ---- 電腦商人控制列（v2.6）----
                // 一局 4 席（真人＋電腦）：真人先佔，剩下幾個空位就能加幾個電腦商人。
                float aiY = y + btnH + gapB;
                float bw = Mathf.Clamp(w * 0.095f, 62f, 84f);
                float lw = Mathf.Clamp(w * 0.26f, 132f, 210f);
                int afs = Fs(hintH, 0.52f, 18, 26);

                int roomLeft = (f.Lobby != null && f.Lobby.names != null)
                    ? NetServer.MaxPlayers - f.Lobby.names.Length : NetServer.MaxPlayers - 1;
                bool canAdd = roomLeft > 0 && f.AiCount < GameFlow.MaxAi;

                // 只有房主能改；客機看到的是一般提示（沒有按鈕）
                if (!_aiApplied && f.Server != null)
                {
                    _aiApplied = true;
                    f.AiLevel = (AiSkill)_aiLevel;
                    f.SetAiCount(_aiCount);
                }

                if (Ui.Button(new Rect(x, aiY, bw, hintH), "－", 0, null, afs))
                {
                    if (f.AiCount > 0) { f.SetAiCount(f.AiCount - 1); _aiCount = f.AiCount; SavePrefs(); }
                    SfxBank.Play("sfx_click");
                }
                if (Ui.Button(new Rect(x + w - bw, aiY, bw, hintH), "＋", 0, null, afs))
                {
                    if (canAdd) { f.SetAiCount(f.AiCount + 1); _aiCount = f.AiCount; SavePrefs(); Ui.Toast(Loc.Get("ai_added")); }
                    else Ui.Toast(Loc.Get("ai_full"));
                    SfxBank.Play("sfx_click");
                }
                if (f.AiCount > 0)
                {
                    var lv = new Rect(x + w - bw - 12f - lw, aiY, lw, hintH);
                    if (Ui.Button(lv, Loc.F("ai_level", Loc.AiLevel((int)f.AiLevel)), 0, null,
                                  Mathf.Max(16, Mathf.RoundToInt(afs * 0.82f))))
                    {
                        f.CycleAiLevel(1);
                        _aiLevel = (int)f.AiLevel;
                        SavePrefs();
                        SfxBank.Play("sfx_click");
                    }
                }
                {
                    float mx = x + bw + 12f;
                    float mw2 = w - 2f * bw - 24f - (f.AiCount > 0 ? lw + 12f : 0f);
                    string mid = f.AiCount > 0
                        ? Loc.F("ai_row", f.AiCount)
                        : Loc.Get("ai_row_none");
                    Ui.Label(new Rect(mx, aiY, mw2, hintH), mid, afs, f.AiCount > 0 ? Ui.Gold : Ui.Dim);
                }
            }
            else
            {
                Ui.Label(new Rect(x, y, w, bottomH), Loc.Get("waiting_host"), 30, Ui.Dim, TextAnchor.MiddleCenter);
            }
        }

        private readonly Dictionary<int, GUIStyle> _tfStyles = new Dictionary<int, GUIStyle>();
        private GUIStyle TextFieldStyle(int fontSize = 28)
        {
            GUIStyle st;
            if (_tfStyles.TryGetValue(fontSize, out st)) return st;
            st = new GUIStyle(GUI.skin.textField);
            if (Ui.S(fontSize, TextAnchor.MiddleLeft).font != null) st.font = Ui.S(fontSize, TextAnchor.MiddleLeft).font;
            st.fontSize = fontSize;
            st.alignment = TextAnchor.MiddleLeft;
            st.normal.textColor = Ui.TextCol;
            st.hover.textColor = Ui.TextCol;
            st.focused.textColor = Ui.TextCol;
            st.active.textColor = Ui.TextCol;
            st.clipping = TextClipping.Clip;
            st.padding = new RectOffset(16, 16, 8, 8);
            _tfStyles[fontSize] = st;
            return st;
        }

        // ====================================================================
        //  對局
        // ====================================================================
        private void DrawPlaying(GameFlow f)
        {
            var pub = f.Pub;
            _myId = f.MyId;
            float battleH = Ui.VH * (Ui.Portrait ? 0.265f : 0.285f);
            var battle = new Rect(0, 0, Ui.VW, battleH);
            BattleView.Draw(battle, pub, f.Fx, Time.unscaledTime);

            if (pub == null)
            {
                Ui.Label(new Rect(0, battleH * 0.4f, Ui.VW, 60), Loc.Get("connecting"), 34, Ui.Dim, TextAnchor.MiddleCenter);
                return;
            }

            DrawTopHud(pub, battle);
            float y = battleH;
            float barH = Ui.Portrait ? 142f : 100f;
            DrawCompetitorBar(f, new Rect(0, y, Ui.VW, barH));
            y += barH;
            float tabH = Ui.Portrait ? 120f : 88f;
            DrawTabBar(f, new Rect(0, y, Ui.VW, tabH), pub);
            y += tabH;

            // 首局引導與暗標急單各佔一列：不再蓋住下面的操作台
            float tutH = TutorialRowHeight(f);
            if (tutH > 0) DrawTutorial(f, new Rect(0, y, Ui.VW, tutH));
            y += tutH;

            float sealedH = SealedRowHeight(pub);
            if (sealedH > 0f) { DrawSealedRow(f, pub, new Rect(0, y, Ui.VW, sealedH)); y += sealedH; }

            _content = new Rect(0, y, Ui.VW, Ui.VH - y);
            DrawContent(f, _content, pub);

            if (pub.sprintActive) DrawSprintNotice(pub, battleH);
            DrawPickTargetOverlay(f, pub);
            DrawMissionPanel(f, pub);
            DrawMenu(f);
        }

        // ---- 首局引導（家人「不知道要幹嘛」的解藥）----
        private float _tutDoneAt = -1;
        private bool _tutInit;

        private float TutorialRowHeight(GameFlow f)
        {
            if (f.Priv == null) return 0;
            if (!_tutInit)
            {
                _tutInit = true;
                if (PlayerPrefs.GetInt("WotadTutDone", 0) == 1) TutStep = -1;
            }
            if (TutStep < 0 || TutStep > 3) return 0;
            return Ui.Portrait ? 74f : 62f;
        }

        private void DrawTutorial(GameFlow f, Rect row)
        {
            var pv = f.Priv;
            if (pv == null || TutStep < 0 || TutStep > 3) return;

            if (TutStep == 0 && pv.mats[0] >= 3) TutStep = 1;
            else if (TutStep == 1 && (pv.crafts.Length > 0 || pv.items.Length > 0)) TutStep = 2;
            else if (TutStep == 2 && pv.ordersUsed > 0) { TutStep = 3; _tutDoneAt = Time.unscaledTime; }
            else if (TutStep == 3 && _tutDoneAt > 0 && Time.unscaledTime - _tutDoneAt > 7f)
            {
                TutStep = -1;
                PlayerPrefs.SetInt("WotadTutDone", 1);
                PlayerPrefs.Save();
                return;
            }

            string msg;
            if (TutStep == 0) msg = Loc.En ? "1) Tap Materials -> buy 3 Iron" : "① 點「原料」→ 買 3 個鐵礦";
            else if (TutStep == 1) msg = Loc.En ? "2) Tap Workshop -> craft an Iron Sword" : "② 點「工坊」→ 鍛造一把鐵劍";
            else if (TutStep == 2) msg = Loc.En ? "3) Tap Sales -> sell it to Red" : "③ 點「賣單」→ 把鐵劍賣給紅國";
            else msg = Loc.En ? "Done! You just armed Red with a sword." : "✓ 你剛剛讓紅國多了一個拿劍的士兵！";

            var r = new Rect(row.x + 12, row.y + 6, row.width - 24, row.height - 10);
            Ui.Rect(r, new Color(0.55f, 0.45f, 0.08f, 0.94f));
            Ui.Border(r, 2f, Ui.Gold);
            Ui.Label(r, msg, Fs(r.height, 0.42f, 20, 28), new Color(1f, 0.98f, 0.9f), TextAnchor.MiddleCenter);
        }

        // ---- ☰ 選單（投降按鈕已移除）----
        private void DrawMenu(GameFlow f)
        {
            var btn = new Rect(Ui.VW - 78, 8, 68, 60);
            if (Ui.Button(btn, "☰", 0, null, 30)) MenuOpen = !MenuOpen;
            if (!MenuOpen) return;

            Ui.Shade(0.6f);
            float w = Mathf.Min(Ui.VW - 60, 620);
            float h = 76 + 3 * 86 + 4;
            var r = new Rect((Ui.VW - w) * 0.5f, (Ui.VH - h) * 0.5f, w, h);
            Ui.PanelBox(r, new Color(0.12f, 0.13f, 0.18f), Ui.Gold, 3f);
            Ui.Label(new Rect(r.x + 20, r.y + 14, w - 40, 48), Loc.Get("menu"), 30, Ui.Gold);

            float y = r.y + 76;
            if (Ui.Button(new Rect(r.x + 20, y, w - 40, 76), Loc.Get("help"), 1, null, 28)) { HelpOpen = true; MenuOpen = false; }
            y += 86;
            if (Ui.Button(new Rect(r.x + 20, y, w - 40, 76), Loc.Get("lang"), 0, null, 28)) Loc.Toggle();
            y += 86;
            if (Ui.Button(new Rect(r.x + 20, y, w - 40, 76), Loc.Get("close"), 0, null, 28)) MenuOpen = false;
        }

        private void DrawTopHud(SimSnapshotDto pub, Rect battle)
        {
            float pad = 14;
            float top = battle.y + 8;
            float remain = Mathf.Max(0, (float)(Balance.MatchDuration - pub.t));
            string phaseKey = pub.phase == 1 ? "phase1" : (pub.phase == 2 ? "phase2" : "phase3");

            // 第一列：紅國標籤（左）｜倒數＋階段（中）｜藍國標籤（右）—— 三塊各有自己的區間，不重疊
            float sideW = (Ui.VW - 560) * 0.5f;
            Ui.Label(new Rect(pad, top, sideW, 34), Loc.Get("red_castle"), 22, Ui.Red);
            Ui.Label(new Rect(Ui.VW - pad - sideW, top, sideW, 34), Loc.Get("blue_castle"), 22, Ui.Blue, TextAnchor.MiddleRight);
            Ui.Label(new Rect((Ui.VW - 540) * 0.5f, top - 2, 540, 34),
                Loc.Get("ceasefire") + " " + Mathf.CeilToInt(remain) + "s", 24,
                remain < 60 ? Ui.Red : Ui.TextCol, TextAnchor.MiddleCenter);
            Ui.Label(new Rect((Ui.VW - 540) * 0.5f, top + 30, 540, 30), Loc.Get(phaseKey), 20, Ui.Gold, TextAnchor.MiddleCenter);

            // 第二列：兩條血條
            float barW = (Ui.VW - pad * 2 - 24) * 0.5f;
            float barH = Ui.Portrait ? 40f : 30f;
            int hpFs = Ui.Portrait ? 22 : 20;
            float by = top + 62;
            Ui.Bar(new Rect(pad, by, barW, barH), pub.hpRMax > 0 ? pub.hpR / pub.hpRMax : 0, Ui.Red);
            Ui.Label(new Rect(pad, by, barW, barH), Mathf.CeilToInt(pub.hpR) + " / " + Mathf.CeilToInt(pub.hpRMax),
                hpFs, Color.white, TextAnchor.MiddleCenter);
            Ui.Bar(new Rect(Ui.VW - pad - barW, by, barW, barH), pub.hpBMax > 0 ? pub.hpB / pub.hpBMax : 0, Ui.Blue);
            Ui.Label(new Rect(Ui.VW - pad - barW, by, barW, barH), Mathf.CeilToInt(pub.hpB) + " / " + Mathf.CeilToInt(pub.hpBMax),
                hpFs, Color.white, TextAnchor.MiddleCenter);

            // 軍備存量（在血條下方中間，讓玩家知道兩國還剩多少軍火）
            Ui.Label(new Rect((Ui.VW - 540) * 0.5f, by + barH + 2, 540, 28),
                Loc.Get("arsenal") + "  紅 " + pub.arsenalR + "  /  藍 " + pub.arsenalB, 19, Ui.Dim, TextAnchor.MiddleCenter);

            // v2.4：兩國「當期急需」徽章（自成一行，不壓血條也不壓倒數）
            DrawUrgentBadges(pub, by + barH + 30f);

            // v2.5：戰爭市場徽章（注資／破壞／包場），有才佔位，接在急需徽章下面一行
            float warY = by + barH + 30f;
            if (pub.redUrgentBp >= 0 || pub.blueUrgentBp >= 0)
                warY += Mathf.Clamp(Ui.VH * (Ui.Portrait ? 0.024f : 0.032f), 30f, 46f) + 6f;
            DrawWarBadges(pub, warY);
        }

        /// <summary>
        /// v2.5 §8.3：戰場 HUD 的戰爭市場徽章。
        /// ⚠️ 只寫「哪一國受了什麼」，**不寫是誰做的**（注資／破壞是匿名的）。
        /// 包場是公開指名，所以會寫玩家名。
        /// </summary>
        private void DrawWarBadges(SimSnapshotDto pub, float y)
        {
            string r = WarBadgeText(pub, 0);
            string b = WarBadgeText(pub, 1);
            if (r.Length == 0 && b.Length == 0) return;

            float pad = 14f, gap = 12f;
            float w = Mathf.Clamp((Ui.VW - pad * 2f - gap) * 0.5f, 200f, 560f);
            float h = Mathf.Clamp(Ui.VH * 0.024f, 28f, 42f);
            if (r.Length > 0) WarPill(new Rect(pad, y, w, h), r, 0, TextAnchor.MiddleLeft);
            if (b.Length > 0) WarPill(new Rect(Ui.VW - pad - w, y, w, h), b, 1, TextAnchor.MiddleRight);
        }

        private void WarPill(Rect r, string text, int faction, TextAnchor anchor)
        {
            Color bg = faction == 0 ? new Color(0.32f, 0.10f, 0.10f, 0.94f) : new Color(0.09f, 0.14f, 0.32f, 0.94f);
            Ui.Rect(r, bg);
            Ui.Border(r, 2f, Ui.Line);
            Ui.Label(r, text, Fs(r.height, 0.56f, 15, 24), Ui.TextCol, anchor);
        }

        /// <summary>該國要顯示什麼（空字串 = 什麼都沒有）。</summary>
        private string WarBadgeText(SimSnapshotDto pub, int faction)
        {
            var parts = new List<string>();
            int fi = faction == 0 ? pub.fundItemR : pub.fundItemB;
            float fl = faction == 0 ? pub.fundLeftR : pub.fundLeftB;
            if (fi >= 0 && fl > 0f) parts.Add("＋" + Loc.FundItem(fi) + " " + Mathf.CeilToInt(fl) + "s");

            int wi = faction == 0 ? pub.wsabItemR : pub.wsabItemB;
            float wl = faction == 0 ? pub.wsabLeftR : pub.wsabLeftB;
            if (wi >= 0 && wl > 0f) parts.Add("－" + Loc.WSabItem(wi) + " " + Mathf.CeilToInt(wl) + "s");

            int owner = faction == 0 ? pub.exclOwnerR : pub.exclOwnerB;
            float el = faction == 0 ? pub.exclLeftR : pub.exclLeftB;
            if (owner >= 0 && el > 0f)
            {
                int sec = Mathf.CeilToInt(el);
                if (owner == _myId) parts.Add(Loc.Get("excl_own") + " " + sec + "s");
                else
                {
                    string who = (pub.players != null && owner < pub.players.Length && pub.players[owner] != null)
                                 ? pub.players[owner].name : ("#" + owner);
                    parts.Add(Loc.F("excl_by", who, sec));
                }
            }
            if (parts.Count == 0) return "";
            // 徽章寬度固定，塞三個會溢出 → 最多顯示兩項（包場最優先，因為它會擋別人的按鈕）
            if (parts.Count > 2) parts.RemoveRange(0, parts.Count - 2);
            return Loc.Faction(faction) + "：" + string.Join("　", parts.ToArray());
        }

        /// <summary>
        /// v2.4 §5.1：紅國靠左、藍國靠右各一枚可點擊的緊湊膠囊徽章。
        /// 點下去直接切到工坊並把那一列閃 1.5 秒（HighlightBlueprint）。
        /// </summary>
        private void DrawUrgentBadges(SimSnapshotDto pub, float y)
        {
            int bpR = pub.redUrgentBp, bpB = pub.blueUrgentBp;
            if (bpR < 0 && bpB < 0) return;

            // 徽章自成一行 → 可以用滿整個寬度（中間那塊「軍備」字在上一行，不會被壓到）
            float pad = 14f, gap = 12f;
            float w = Mathf.Clamp((Ui.VW - pad * 2f - gap) * 0.5f, 200f, 560f);
            float h = Mathf.Clamp(Ui.VH * (Ui.Portrait ? 0.024f : 0.032f), 30f, 46f);

            UrgentBadge(new Rect(pad, y, w, h), 0, bpR, pub.redUrgentTag, pub.redUrgentTimer, true);
            UrgentBadge(new Rect(Ui.VW - pad - w, y, w, h), 1, bpB, pub.blueUrgentTag, pub.blueUrgentTimer, false);
        }

        private void UrgentBadge(Rect r, int faction, int bpId, int tag, float remain, bool alignLeft)
        {
            if (bpId < 0) return;
            Color bg = faction == 0 ? new Color(0.34f, 0.09f, 0.08f, 0.96f) : new Color(0.08f, 0.14f, 0.34f, 0.96f);
            Ui.Rect(r, bg);
            Ui.Border(r, 2.5f, Ui.Gold);

            float iconS = r.height - 8f;
            var ir = new Rect(alignLeft ? r.x + 6f : r.xMax - 6f - iconS, r.y + 4f, iconS, iconS);
            var bp = Blueprints.Get(bpId);
            var icon = ArtCatalog.TryLoad("Icons", bp.Key);
            if (icon != null) Ui.Tex(ir, icon, Color.white);
            else Ui.Tex(ir, ArtCatalog.Shape("diamond"), Ui.Gold);

            float tx = alignLeft ? ir.xMax + 6f : r.x + 8f;
            float tw = r.width - iconS - 20f;
            string text = Loc.Get("urgent_prefix") + "：" + Loc.UrgentTag(tag) + " " + Loc.Blueprint(bpId)
                          + " +" + Mathf.RoundToInt((float)Balance.UrgentPriceBonus * 100f - 100f) + "%"
                          + " (" + Mathf.CeilToInt(Mathf.Max(0f, remain)) + "s)";
            var tr = new Rect(tx, r.y, tw, r.height);
            int fs = Fs(r.height, 0.52f, 16, 24);
            // 先按「不換行」量一次，真的塞不下就自動降字級（絕不折成兩行衝出膠囊）
            while (fs > 14 && Ui.SNoWrap(fs, TextAnchor.MiddleLeft).CalcSize(new GUIContent(text)).x > tw) fs--;
            Ui.LabelNoWrap(tr, text, fs, Color.white, alignLeft ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);

            if (GUI.Button(r, GUIContent.none, GUIStyle.none))
            {
                Tab = 1;                        // 跳到工坊
                HighlightBlueprint(bpId);
                SfxBank.Play("sfx_click");
            }
        }

        private void DrawCompetitorBar(GameFlow f, Rect r)
        {
            var pub = f.Pub;
            Ui.Rect(r, new Color(0.09f, 0.10f, 0.14f));
            Ui.Border(r, 1.5f, Ui.Line);
            if (pub == null || pub.players == null) return;

            int n = pub.players.Length;
            float gap = 8;
            float cw = (r.width - gap * (n + 1)) / Mathf.Max(1, n);
            float h = r.height - 16;

            for (int i = 0; i < n; i++)
            {
                var p = pub.players[i];
                var cr = new Rect(r.x + gap + i * (cw + gap), r.y + 8, cw, h);
                bool me = p.id == f.MyId;
                Ui.PanelBox(cr, me ? new Color(0.22f, 0.26f, 0.34f) : Ui.Panel, me ? Ui.Gold : Ui.Line, me ? 2.5f : 1.5f);

                // 頭像
                float av = Mathf.Max(20f, h - 16);
                var avRect = new Rect(cr.x + 8, cr.y + 8, av, av);
                var portrait = ArtCatalog.TryLoad("Portraits", "portrait_p" + (p.id + 1));
                if (portrait != null) Ui.Tex(avRect, portrait, Color.white);
                else Ui.Tex(avRect, ArtCatalog.Shape("circle"),
                    p.id == 0 ? new Color(0.9f, 0.5f, 0.3f) : (p.id == 1 ? new Color(0.4f, 0.7f, 0.9f) : (p.id == 2 ? new Color(0.5f, 0.85f, 0.5f) : new Color(0.85f, 0.75f, 0.4f))));

                float tx = avRect.xMax + 10;
                float tw = cr.width - (tx - cr.x) - 8;
                // 三行用 40% / 30% / 30% 分配（等高會讓 20 級字的下半截壓到下面那一行）
                float bName = h * 0.40f, bCash = h * 0.30f;
                Ui.Label(new Rect(tx, cr.y + 2, tw, bName), p.name, Fs(bName, 0.66f, 16, 24), me ? Ui.Gold : Ui.TextCol);
                Ui.Label(new Rect(tx, cr.y + 2 + bName, tw, bCash), Ui.Money(p.cash) + "G", Fs(bCash, 0.66f, 13, 22), Ui.Dim);

                // 狀態圖示（不用 emoji：動態字型沒有 emoji，會變成空框）
                float ix = tx;
                float sy = cr.y + 2 + bName + bCash;
                int sf = Fs(bCash, 0.60f, 13, 20);
                if (!p.online) { Ui.Label(new Rect(ix, sy, tw, bCash), Loc.Get("disconnected"), sf, Ui.Dim); }
                else
                {
                    float iw = Mathf.Clamp(tw * 0.34f, 46f, 72f);
                    if (p.blR > 0) { Ui.Label(new Rect(ix, sy, iw, bCash), (Loc.En ? "R" : "紅") + "✕" + Mathf.CeilToInt(p.blR), sf, Ui.Red); ix += iw + 4f; }
                    if (p.blB > 0) { Ui.Label(new Rect(ix, sy, iw, bCash), (Loc.En ? "B" : "藍") + "✕" + Mathf.CeilToInt(p.blB), sf, Ui.Blue); ix += iw + 4f; }
                    if (p.shield > 0) { Ui.Label(new Rect(ix, sy, iw, bCash), (Loc.En ? "S" : "護") + Mathf.CeilToInt(p.shield), sf, Ui.Gold); }
                }

                // v2.7 自己的任務進度：三顆小點（別人看不到，所以只在「我」這一格畫）
                if (me) DrawMissionPips(f, cr, bCash);
                else if (p.id != f.MyId && GUI.Button(cr, GUIContent.none, GUIStyle.none))
                {
                    PickTargetSkill = 0;
                    Ui.Toast(Loc.Get("pick_target"));
                }
                // 點自己 → 展開任務卡
                if (me && GUI.Button(cr, GUIContent.none, GUIStyle.none))
                    MissionPanelOpen = !MissionPanelOpen;
            }
        }

        /// <summary>我這一格右下角的三顆任務點：亮 = 已鎖定／已達成。</summary>
        private void DrawMissionPips(GameFlow f, Rect cr, float bandH)
        {
            var ms = f.Priv != null ? f.Priv.missions : null;
            float d = Mathf.Clamp(cr.height * 0.155f, 12f, 22f);
            float gap = d * 0.5f;
            float totalW = 3 * d + 2 * gap;
            float px = cr.xMax - totalW - 10;
            float py = cr.yMax - d - 8;
            for (int i = 0; i < 3; i++)
            {
                bool done = ms != null && i < ms.Length && ms[i].done;
                var icon = ArtCatalog.Shape(done ? "diamond" : "ring");
                var col = done ? Ui.Gold : new Color(0.50f, 0.53f, 0.64f, 0.95f);
                if (icon != null) Ui.Tex(new Rect(px + i * (d + gap), py, d, d), icon, col);
            }
        }


        private void DrawTabBar(GameFlow f, Rect r, SimSnapshotDto pub)
        {
            Ui.Rect(r, new Color(0.08f, 0.09f, 0.12f));
            string[] keys = { "tab_mat", "tab_craft", "tab_sell", "tab_bond", "tab_war" };
            float gap = 6;
            float bw = (r.width - gap * 6) / 5f;
            for (int i = 0; i < keys.Length; i++)
            {
                var br = new Rect(r.x + gap + i * (bw + gap), r.y + 6, bw, r.height - 12);
                bool active = Tab == i;
                Ui.Rect(br, active ? Ui.PanelLight : new Color(0.12f, 0.13f, 0.17f));
                Ui.Border(br, active ? 3f : 1.5f, active ? Ui.Gold : Ui.Line);
                Ui.Label(br, Loc.Get(keys[i]), Fs(br.height, 0.34f, 20, 30), active ? Ui.Gold : Ui.Dim, TextAnchor.MiddleCenter);
                if (HasBadge(f, pub, i))
                    Ui.Tex(new Rect(br.xMax - 26, br.y + 6, 18, 18), ArtCatalog.Shape("circle"), Ui.Red);
                if (GUI.Button(br, GUIContent.none, GUIStyle.none)) { Tab = i; SfxBank.Play("sfx_click"); }
            }
        }

        private bool HasBadge(GameFlow f, SimSnapshotDto pub, int tab)
        {
            var pv = f.Priv;
            if (pv == null) return false;
            switch (tab)
            {
                case 1: return pv.crafts.Length < pv.slots;
                case 2:
                    {
                        if (pv.items == null) return false;
                        for (int i = 0; i < pv.items.Length; i++) if (pv.items[i].state == 0) return true;
                        return false;
                    }
                case 3: return pv.cash > pub.bondR;
                // v2.5：只在「拍賣進行中」亮紅點。
                // （不要用「有錢可以注資」——那幾乎整場都成立，紅點會變成噪音）
                case 4: return pub.exclAucRemain > 0f;
            }
            return false;
        }

        // ====================================================================
        //  四個頁籤
        // ====================================================================
        private void DrawContent(GameFlow f, Rect area, SimSnapshotDto pub)
        {
            var pv = f.Priv;
            if (pv == null)
            {
                Ui.Label(area, Loc.Get("connecting"), 30, Ui.Dim, TextAnchor.MiddleCenter);
                return;
            }
            var inner = new Rect(area.x + 14, area.y + 12, area.width - 28, area.height - 24);
            switch (Tab)
            {
                case 0: DrawMaterials(f, inner, pub, pv); break;
                case 1: DrawWorkshop(f, inner, pub, pv); break;
                case 2: DrawSales(f, inner, pub, pv); break;
                case 3: DrawBonds(f, inner, pub, pv); break;
                case 4: DrawWarMarket(f, inner, pub, pv); break;
            }
        }

        // ---------------------------------------------------------------- 原料
        private void DrawMaterials(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv)
        {
            float gap = 10f;
            float sumH = Mathf.Clamp(a.height * 0.17f, 62f, 96f);
            float rowH = Mathf.Max(72f, (a.height - sumH - gap * 3f) / 3f);
            float pad = 12f;

            for (int m = 0; m < 3; m++)
            {
                var r = new Rect(a.x, a.y + m * (rowH + gap), a.width, rowH);
                Ui.PanelBox(r);

                // 圖示
                float iconS = Mathf.Clamp(rowH - 22f, 42f, 128f);
                var ir = new Rect(r.x + pad, r.y + (rowH - iconS) * 0.5f, iconS, iconS);
                var icon = ArtCatalog.TryLoad("Icons", m == 0 ? "res_iron" : (m == 1 ? "res_gunpowder" : "res_mana"));
                if (icon != null) Ui.Tex(ir, icon, Color.white);
                else
                {
                    Color c = m == 0 ? new Color(0.55f, 0.62f, 0.72f) : (m == 1 ? new Color(0.45f, 0.42f, 0.4f) : new Color(0.7f, 0.45f, 0.9f));
                    Ui.Tex(ir, ArtCatalog.Shape(m == 2 ? "diamond" : "roundrect"), c);
                    Ui.Label(ir, m == 0 ? "鐵" : (m == 1 ? "火" : "魔"), Fs(iconS, 0.30f, 20, 34), Color.white, TextAnchor.MiddleCenter);
                }

                // 右側：價格 + 三顆買按鈕（由右往左量，保證不與文字欄重疊）
                float bw = Mathf.Clamp(a.width * 0.105f, 76f, 148f);
                float bGap = 6f;
                float bh = Mathf.Clamp(rowH * 0.58f, 46f, 96f);
                float bx = r.xMax - pad - bw * 3f - bGap * 2f;
                float by = r.y + (rowH - bh) * 0.5f;
                float priceW = Mathf.Clamp(a.width * 0.085f, 92f, 160f);
                float priceX = Mathf.Max(ir.xMax + 120f, bx - priceW - 8f);

                // 中間：名稱 / 你的庫存＋市場庫存 / 庫存條
                float tx = ir.xMax + 14f;
                float midW = Mathf.Max(110f, priceX - tx - 10f);
                float b1 = rowH * 0.42f, b2 = rowH * 0.30f, b3 = rowH * 0.24f;
                float ty = r.y + (rowH - (b1 + b2 + b3)) * 0.5f;
                string nameKey = m == 0 ? "mat_iron" : (m == 1 ? "mat_powder" : "mat_mana");
                Ui.Label(new Rect(tx, ty, midW, b1), Loc.Get(nameKey), Fs(b1, 0.82f, 20, 32));
                Ui.Label(new Rect(tx, ty + b1, midW * 0.46f, b2), Loc.Get("your_stock") + " " + pv.mats[m],
                    Fs(b2, 0.72f, 16, 26), Ui.Gold);
                Ui.Label(new Rect(tx + midW * 0.46f, ty + b1, midW * 0.54f, b2),
                    Loc.Get("stock") + " " + pub.matStock[m] + "/" + pub.matMax[m], Fs(b2, 0.68f, 15, 24), Ui.Dim);
                Ui.Bar(new Rect(tx, ty + b1 + b2, midW, Mathf.Max(14f, b3 - 4f)),
                    pub.matMax[m] > 0 ? (float)pub.matStock[m] / pub.matMax[m] : 0, new Color(0.4f, 0.7f, 0.5f));

                int price = pub.matPrice[m];
                Ui.Label(new Rect(priceX, r.y + (rowH - 44f) * 0.5f, priceW, 44f), price + "G",
                    Fs(rowH, 0.28f, 20, 30), Ui.Gold, TextAnchor.MiddleRight);

                string block = pub.matStock[m] <= 0 ? Loc.Get("sold_out") : (pv.cash < price ? Loc.Get("not_enough_cash") : null);
                int bfs = Fs(bh, 0.32f, 18, 28);
                int bfs2 = Fs(bh, 0.26f, 16, 24);
                if (Ui.Button(new Rect(bx, by, bw, bh), "x1", 1, block, bfs)) { Cmd(f, "buy_mat", m, 1, 0); SfxBank.Play("sfx_click"); }
                if (Ui.Button(new Rect(bx + bw + bGap, by, bw, bh), "x5", 1, block, bfs)) { Cmd(f, "buy_mat", m, 5, 0); SfxBank.Play("sfx_click"); }
                if (Ui.Button(new Rect(bx + (bw + bGap) * 2f, by, bw, bh), Loc.Get("buy_max"), 1, block, bfs2)) { Cmd(f, "buy_mat", m, 99, 1); SfxBank.Play("sfx_click"); }
            }

            // 底部摘要（吃掉剩下的空間，順便提醒重要資訊）
            float sy = a.y + 3f * (rowH + gap);
            var sr = new Rect(a.x, sy, a.width, Mathf.Max(0f, a.yMax - sy));
            if (sr.height > 20f)
            {
                Ui.PanelBox(sr, new Color(0.11f, 0.12f, 0.16f));
                int wh = pv.items != null ? pv.items.Length : 0;
                float sh = sr.height / 2f;
                Ui.Label(new Rect(sr.x + 14, sr.y + 2, sr.width - 28, sh - 2),
                    (Loc.En ? "Cash " : "現金 ") + Ui.Money(pv.cash) + "G　　" +
                    (Loc.En ? "Warehouse " : "倉庫 ") + wh + (Loc.En ? " pcs" : " 件") + "　　" +
                    (Loc.En ? "Trade " : "累計交易 ") + Ui.Money(pv.vol[0] + pv.vol[1]) + "G" +
                    (Loc.En ? " → slots " : " → 鍛造槽 ") + pv.slots, Fs(sh, 0.62f, 17, 26), Ui.TextCol);
                Ui.Label(new Rect(sr.x + 14, sr.y + sh, sr.width - 28, sr.height - sh - 4),
                    Loc.F("unlock_slots", Balance.Slot3UnlockVolume, Balance.Slot4UnlockVolume),
                    Fs(sr.height - sh, 0.50f, 15, 22), Ui.Dim);
            }
        }

        // ---------------------------------------------------------------- 工坊
        private float WorkshopSideNaturalH(PrivDto pv, bool wide)
        {
            int n = Mathf.Max(1, pv.slots);
            float fakeH = wide ? 118f : 78f;
            float slotH = wide ? 68f : 62f;
            return fakeH + 12f + 32f + n * (slotH + 6f) + 38f;
        }

        private void DrawWorkshop(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv)
        {
            bool wide = !Ui.Portrait && a.width > a.height * 1.4f;
            if (wide)
            {
                // 橫式：左邊藍圖清單、右邊假貨開關 + 鍛造槽
                float lw = a.width * 0.58f;
                DrawBlueprintList(f, new Rect(a.x, a.y, lw, a.height), pub, pv);
                DrawWorkshopSide(f, new Rect(a.x + lw + 14f, a.y, a.width - lw - 14f, a.height), pv, true);
            }
            else
            {
                float sideH = Mathf.Min(WorkshopSideNaturalH(pv, false), a.height * 0.55f);
                DrawWorkshopSide(f, new Rect(a.x, a.y, a.width, sideH), pv, false);
                float used = sideH + 10f;
                DrawBlueprintList(f, new Rect(a.x, a.y + used, a.width, Mathf.Max(60f, a.height - used)), pub, pv);
            }
        }

        private void DrawWorkshopSide(GameFlow f, Rect a, PrivDto pv, bool wide)
        {
            int n = Mathf.Max(1, pv.slots);
            float pad = 12f;
            // 橫式時下方注定會有剩餘空間 → 先鋪一層容器底色，空的地方看起來是「留白」不是「壞掉」
            if (wide) Ui.PanelBox(a, new Color(0.085f, 0.095f, 0.12f, 1f), new Color(0.18f, 0.20f, 0.26f), 1.5f);
            const float fixedPart = 12f + 32f + 38f;      // 假貨列後的間距 + 槽位標題 + 底部提示
            float fakeH = Mathf.Clamp(a.height - fixedPart - n * 56f, wide ? 88f : 66f, wide ? 130f : 86f);
            float slotH = Mathf.Clamp((a.height - fixedPart - fakeH) / n - 6f, 42f, 72f);

            float y = a.y;
            var fr = new Rect(a.x, y, a.width, fakeH);
            Ui.PanelBox(fr, _fake ? new Color(0.24f, 0.12f, 0.12f) : Ui.Panel);
            bool inlineHint = fakeH < 104f;
            float box = Mathf.Clamp(fakeH - 24f, 34f, 46f);
            int lfs = Fs(box, 0.58f, 16, 27);
            if (inlineHint)
            {
                // 矮的時候：勾選框＋標籤佔左欄、說明佔右欄。兩者各有自己的欄位，不會疊在一起。
                float labelW = Mathf.Clamp(fr.width * 0.34f, 150f, 330f);
                _fake = Ui.Toggle(new Rect(fr.x + pad, fr.y + (fakeH - box) * 0.5f, box + 12f + labelW, box),
                    _fake, Loc.Get("counterfeit"), lfs);
                float hx = fr.x + pad + box + 22f + labelW;
                Ui.Label(new Rect(hx, fr.y + 4f, Mathf.Max(60f, fr.xMax - pad - hx), fakeH - 8f),
                    Loc.Get("counterfeit_hint"), Fs(fakeH, 0.24f, 14, 21), Ui.Dim);
            }
            else
            {
                // 高的時候：標籤在上、說明在下，各佔一列
                _fake = Ui.Toggle(new Rect(fr.x + pad, fr.y + 10f, fr.width - pad * 2f, box),
                    _fake, Loc.Get("counterfeit"), lfs);
                float hh = fakeH - box - 26f;
                Ui.Label(new Rect(fr.x + pad, fr.y + box + 18f, fr.width - pad * 2f, hh),
                    Loc.Get("counterfeit_hint"), Fs(hh, 0.62f, 15, 21), Ui.Dim);
            }
            y += fakeH + 12f;

            Ui.Label(new Rect(a.x, y, 440f, 32f), Loc.Get("slots") + " " + pv.crafts.Length + "/" + pv.slots,
                Fs(32f, 0.72f, 18, 24), Ui.Dim);
            y += 32f;

            for (int i = 0; i < n; i++)
            {
                var r = new Rect(a.x, y + i * (slotH + 6f), a.width, slotH);
                Ui.PanelBox(r, new Color(0.11f, 0.12f, 0.16f));
                CraftDto job = null;
                for (int k = 0; k < pv.crafts.Length; k++) if (pv.crafts[k].slot == i) job = pv.crafts[k];
                if (job == null)
                {
                    Ui.Label(new Rect(r.x + 14, r.y, r.width - 28, r.height), "— " + Loc.Get("craft"),
                        Fs(slotH, 0.34f, 17, 24), Ui.Dim);
                }
                else
                {
                    float p01 = job.total > 0 ? 1f - job.remain / job.total : 0f;
                    float nb = slotH * 0.46f;
                    Ui.Label(new Rect(r.x + 14, r.y + 2, r.width - 130, nb),
                        Loc.Blueprint(job.bp) + (job.fake ? " (假)" : ""), Fs(nb, 0.62f, 17, 24),
                        job.fake ? new Color(1f, 0.7f, 0.6f) : Ui.TextCol);
                    Ui.Bar(new Rect(r.x + 14, r.y + nb + 4, r.width - 28, Mathf.Max(14f, slotH - nb - 8)), p01,
                        job.fake ? Ui.Danger : Ui.Green);
                    Ui.Label(new Rect(r.xMax - 116, r.y + 2, 100, nb), Mathf.CeilToInt(job.remain) + "s",
                        Fs(nb, 0.58f, 16, 22), Ui.Dim, TextAnchor.MiddleRight);
                }
            }
            y += n * (slotH + 6f);

            float hintH = a.yMax - y;
            if (hintH > 18f)
                Ui.Label(new Rect(a.x, y, a.width, hintH),
                    Loc.F("unlock_slots", Balance.Slot3UnlockVolume, Balance.Slot4UnlockVolume),
                    Fs(hintH, 0.52f, 15, 20), Ui.Dim);
        }

        private void DrawBlueprintList(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv)
        {
            int n = Blueprints.All.Length;
            float gap = 5f;
            float rowH = FillH(a.height, n, gap, 50f, 112f);
            float y = a.y;
            for (int b = 0; b < n; b++)
            {
                var bp = Blueprints.All[b];
                var r = new Rect(a.x, y, a.width, rowH);
                bool locked = bp.Phase > pub.phase;
                Ui.PanelBox(r, locked ? new Color(0.10f, 0.10f, 0.12f) : Ui.Panel);

                // v2.4：從急需徽章跳過來的那一列閃 1.5 秒（金框呼吸）
                if (_hiBp == b && Time.unscaledTime < _hiUntil)
                    Ui.Border(r, 3f + 2f * Mathf.PingPong(Time.unscaledTime * 5f, 1f), Ui.Gold);

                float pad = 8f;
                float iconS = Mathf.Clamp(rowH - 10f, 30f, 76f);
                var ir = new Rect(r.x + pad, r.y + (rowH - iconS) * 0.5f, iconS, iconS);
                var icon = ArtCatalog.TryLoad("Icons", bp.Key);
                if (icon != null) Ui.Tex(ir, icon, Color.white);
                else Ui.Tex(ir, ArtCatalog.Shape("diamond"), locked ? new Color(0.3f, 0.3f, 0.34f) : new Color(0.75f, 0.7f, 0.45f));

                float bw = Mathf.Clamp(rowH * 2.1f, 104f, 170f);
                float bh = Mathf.Clamp(rowH - 10f, 34f, 62f);
                float bx = r.xMax - bw - pad;
                float priceW = a.width > 560f ? Mathf.Clamp(a.width * 0.16f, 88f, 170f) : 0f;

                float tx = ir.xMax + 10f;
                float midW = Mathf.Max(80f, bx - priceW - tx - 10f);
                float b1 = rowH * 0.54f, b2 = rowH * 0.42f;
                float ty = r.y + (rowH - (b1 + b2)) * 0.5f;

                // v2.4：急需標籤（由右往左量，先扣掉標籤寬度，絕不擠壓鍛造按鈕）
                int badge = UrgentBadgeKind(pub, b);
                float badgeW = badge == 0 ? 0f : Mathf.Clamp(rowH * 1.35f, 52f, 88f);
                float nameW = Mathf.Max(60f, midW - (badge == 0 ? 0f : badgeW + 6f));
                Ui.Label(new Rect(tx, ty, nameW, b1), Loc.Blueprint(b), Fs(b1, 0.86f, 18, 28), locked ? Ui.Dim : Ui.TextCol);
                if (badge != 0)
                {
                    float pillH = Mathf.Clamp(b1 * 0.66f, 20f, 34f);
                    var pr = new Rect(tx + nameW + 6f, ty + (b1 - pillH) * 0.5f, badgeW, pillH);
                    Color pc = badge == 1 ? new Color(0.62f, 0.16f, 0.14f)
                             : (badge == 2 ? new Color(0.16f, 0.34f, 0.66f) : new Color(0.45f, 0.26f, 0.68f));
                    Ui.Rect(pr, pc);
                    Ui.Border(pr, 1.5f, Color.white);
                    string bk = badge == 1 ? "badge_red_urgent" : (badge == 2 ? "badge_blue_urgent" : "badge_both_urgent");
                    Ui.Label(pr, Loc.Get(bk), Fs(pillH, 0.60f, 13, 20), Color.white, TextAnchor.MiddleCenter);
                }
                Ui.Label(new Rect(tx, ty + b1, midW, b2), NeedsText(bp, _fake), Fs(b2, 0.72f, 13, 21), Ui.Dim);
                if (priceW > 0f)
                {
                    Ui.Label(new Rect(bx - priceW - 4f, ty, priceW, b1), bp.Price + "G", Fs(b1, 0.80f, 17, 24), Ui.Gold, TextAnchor.MiddleRight);
                    Ui.Label(new Rect(bx - priceW - 4f, ty + b1, priceW, b2), bp.CraftTime.ToString("0.0") + "s",
                        Fs(b2, 0.72f, 13, 20), Ui.Dim, TextAnchor.MiddleRight);
                }

                string block = null;
                if (locked) block = Loc.F("locked_phase", bp.Phase);
                else if (pv.crafts.Length >= pv.slots) block = Loc.Get("no_free_slot");
                else if (!HasMaterials(pv, bp, _fake)) block = Loc.Get("not_enough_mat");

                if (Ui.Button(new Rect(bx, r.y + (rowH - bh) * 0.5f, bw, bh), Loc.Get("craft"), 1, block,
                        Fs(bh, 0.42f, 17, 26)))
                { Cmd(f, "craft", b, 0, 0, _fake); SfxBank.Play("sfx_craft"); }
                y += rowH + gap;
            }
        }

        /// <summary>v2.4：這個藍圖是誰的當期急需 → 0 無 / 1 紅急 / 2 藍急 / 3 雙急。</summary>
        private static int UrgentBadgeKind(SimSnapshotDto pub, int bp)
        {
            if (pub == null) return 0;
            bool r = pub.redUrgentBp == bp;
            bool b = pub.blueUrgentBp == bp;
            if (r && b) return 3;
            if (r) return 1;
            if (b) return 2;
            return 0;
        }

        private static bool HasMaterials(PrivDto pv, Blueprint bp, bool fake)
        {
            int i = fake ? Half(bp.Iron) : bp.Iron;
            int p = fake ? Half(bp.Powder) : bp.Powder;
            int m = fake ? Half(bp.Mana) : bp.Mana;
            return pv.mats[0] >= i && pv.mats[1] >= p && pv.mats[2] >= m;
        }

        private static int Half(int v) { if (v <= 0) return 0; int h = Mathf.CeilToInt(v * 0.5f); return h < 1 ? 1 : h; }

        private static string NeedsText(Blueprint bp, bool fake)
        {
            return Loc.Get("need") + " " + Part("鐵", fake ? Half(bp.Iron) : bp.Iron)
                + Part("火", fake ? Half(bp.Powder) : bp.Powder)
                + Part("魔", fake ? Half(bp.Mana) : bp.Mana);
        }

        private static string Part(string n, int v) { return v <= 0 ? "" : " " + n + v; }

        // ---------------------------------------------------------------- 賣單
        private void DrawSales(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv)
        {
            // 購買力（該國越吃緊，願付價越高）
            float infoH = Mathf.Clamp(a.height * 0.10f, 44f, 64f);
            var info = new Rect(a.x, a.y, a.width, infoH);
            Ui.PanelBox(info);
            string pr = PowText(pub.buyPowR), pb = PowText(pub.buyPowB);
            int ifs = Fs(infoH, 0.42f, 19, 26);
            Ui.Label(new Rect(info.x + 14, info.y, a.width * 0.48f, infoH), Loc.Get("red") + " " + pr, ifs, Ui.Red);
            Ui.Label(new Rect(info.x + a.width * 0.5f, info.y, a.width * 0.5f - 14, infoH), Loc.Get("blue") + " " + pb,
                ifs, Ui.Blue, TextAnchor.MiddleRight);

            float y = a.y + infoH + 10f;
            float restH = Mathf.Max(120f, a.yMax - y);

            var mine = new List<OrderDto>();
            var others = new List<OrderDto>();
            if (pub.orders != null)
                for (int i = 0; i < pub.orders.Length; i++)
                {
                    var o = pub.orders[i];
                    if (o.seller == f.MyId) mine.Add(o); else others.Add(o);
                }

            var free = new List<ItemDto>();
            if (pv.items != null)
                for (int i = 0; i < pv.items.Length; i++) if (pv.items[i].state == 0) free.Add(pv.items[i]);

            bool wide = a.width > a.height * 1.5f;
            if (wide)
            {
                float lw = a.width * 0.55f;
                DrawWarehouse(f, new Rect(a.x, y, lw, restH), pub, pv, free);
                DrawMarket(f, new Rect(a.x + lw + 12f, y, a.width - lw - 12f, restH), pub, pv, mine, others);
            }
            else
            {
                // 直式：兩塊都「依內容給高度」，剩下的空間拿來放提示，不會出現一整片空洞
                float needWh = 34f + Mathf.Max(1, free.Count) * 88f + 56f;
                float whH = Mathf.Clamp(Mathf.Min(restH * 0.52f, needWh), 170f, Mathf.Max(170f, restH - 190f));
                DrawWarehouse(f, new Rect(a.x, y, a.width, whH), pub, pv, free);

                float my = y + whH + 10f;
                int mktRows = Mathf.Max(1, mine.Count + others.Count);
                float needMkt = 34f + mktRows * 76f + 56f;
                float room = restH - whH - 10f;
                float mktH = Mathf.Clamp(Mathf.Min(room, needMkt), 150f, Mathf.Max(150f, room));
                DrawMarket(f, new Rect(a.x, my, a.width, mktH), pub, pv, mine, others);

                float ty = my + mktH + 10f;
                float tipH = a.yMax - ty;
                if (tipH >= 120f)
                {
                    // 提示盒做「緊湊版」並置中，不要把剩下的空間灌成一整片空盒
                    float th = Mathf.Min(tipH, 200f);
                    DrawSalesTip(new Rect(a.x, ty + (tipH - th) * 0.5f, a.width, th));
                }
            }
        }

        /// <summary>賣單頁的教學提示（填滿剩餘空間，順便把「怎麼賺」講清楚）。</summary>
        private void DrawSalesTip(Rect r)
        {
            Ui.PanelBox(r, new Color(0.10f, 0.11f, 0.15f), new Color(0.20f, 0.22f, 0.28f), 1.5f);
            string body = Loc.En
                ? "Selling to a side pushes the front line toward the enemy castle.\n" +
                  "The more desperate a side is, the more it pays (see buying power above).\n" +
                  "Listing cap 6. Trading more raises your bond cap."
                : "賣給哪一國，戰線就往那邊推；被打穿的那國就輸了。\n" +
                  "越吃緊的國家願付越高價（看上方購買力指示）。\n" +
                  "掛單上限 6 張；累計交易越多，債券上限越高。";
            float pad = 14f;
            float band = (r.height - pad * 2f) / 3f;
            Ui.Label(new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.height - pad * 2f),
                body, Fs(band, 0.55f, 16, 24), Ui.Dim, TextAnchor.UpperLeft);
        }

        private void DrawWarehouse(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv, List<ItemDto> free)
        {
            Ui.PanelBox(new Rect(a.x - 6f, a.y - 6f, a.width + 12f, a.height + 12f),
                new Color(0.085f, 0.095f, 0.12f, 1f), new Color(0.18f, 0.20f, 0.26f), 1.5f);
            Ui.Label(new Rect(a.x, a.y, a.width * 0.62f, 30f), Loc.Get("warehouse") + " " + free.Count,
                Fs(30f, 0.80f, 18, 24), Ui.Dim);
            float y = a.y + 34f;
            float listH = Mathf.Max(52f, a.yMax - y - 48f);
            // 一頁塞幾列用「標準列高」估；實際列高則把可用高度平均分給這一頁真正會出現的列
            int cap = FitRows(listH, 62f, 6f);
            int visible = Mathf.Max(1, Mathf.Min(free.Count, cap));
            float rowH = Mathf.Clamp(listH / visible - 6f, 50f, 96f);
            int pages = Mathf.Max(1, Mathf.CeilToInt(free.Count / (float)cap));
            if (Page >= pages) Page = 0;
            if (Page < 0) Page = pages - 1;

            if (free.Count == 0)
            {
                float h = Mathf.Min(74f, listH);
                Ui.PanelBox(new Rect(a.x, y, a.width, h));
                Ui.Label(new Rect(a.x + 14, y, a.width - 28, h), Loc.Get("no_items"), Fs(h, 0.34f, 17, 23), Ui.Dim);
            }
            else
            {
                int start = Page * cap;
                int end = Mathf.Min(free.Count, start + cap);
                for (int i = start; i < end; i++)
                {
                    var it = free[i];
                    var bp = Blueprints.Get(it.bp);
                    var r = new Rect(a.x, y, a.width, rowH);
                    Ui.PanelBox(r);

                    float pad = 8f;
                    float iconS = Mathf.Clamp(rowH - 12f, 34f, 64f);
                    var ir = new Rect(r.x + pad, r.y + (rowH - iconS) * 0.5f, iconS, iconS);
                    var icon = ArtCatalog.TryLoad("Icons", bp.Key);
                    if (icon != null) Ui.Tex(ir, icon, Color.white);
                    else Ui.Tex(ir, ArtCatalog.Shape("diamond"), it.fake ? new Color(0.9f, 0.4f, 0.35f) : new Color(0.75f, 0.7f, 0.45f));

                    // 兩顆賣出按鈕（由右往左量）
                    float bw = Mathf.Clamp(a.width * 0.26f, 110f, 250f);
                    float bh = Mathf.Clamp(rowH - 12f, 38f, 72f);
                    float bx2 = r.xMax - pad - bw;
                    float bx1 = bx2 - bw - 8f;
                    float nameW = Mathf.Max(70f, bx1 - ir.xMax - 16f);
                    Ui.Label(new Rect(ir.xMax + 10f, r.y, nameW, rowH), Loc.Blueprint(it.bp) + (it.fake ? " ⚠" : ""),
                        Fs(rowH, 0.36f, 17, 26), it.fake ? new Color(1f, 0.7f, 0.6f) : Ui.TextCol);

                    int ceilR = pub.redUrgentBp == it.bp
                        ? Balance.UrgentCeilingPrice(bp, pub.distR)      // v2.4：急需國願付 +20%
                        : Balance.CeilingPrice(bp, pub.distR);
                    int ceilB = pub.blueUrgentBp == it.bp
                        ? Balance.UrgentCeilingPrice(bp, pub.distB)
                        : Balance.CeilingPrice(bp, pub.distB);
                    bool hotR = pub.redUrgentBp == it.bp;
                    bool hotB = pub.blueUrgentBp == it.bp;
                    string blR = pv.bl[0] > 0 ? Loc.F("blacklisted", Mathf.CeilToInt(pv.bl[0])) : null;
                    string blB = pv.bl[1] > 0 ? Loc.F("blacklisted", Mathf.CeilToInt(pv.bl[1])) : null;
                    if (pv.ordersUsed >= Balance.MaxOrders) { blR = Loc.Get("too_many_orders"); blB = Loc.Get("too_many_orders"); }
                    // v2.5 獨家供應權：別人包場期間不能掛該國的單（掛了不會成交＝以為系統壞了）
                    if (pub.exclOwnerR >= 0 && pub.exclLeftR > 0f && pub.exclOwnerR != _myId)
                        blR = Loc.F("war_excl_locked_btn", pub.players != null && pub.exclOwnerR < pub.players.Length && pub.players[pub.exclOwnerR] != null
                                   ? pub.players[pub.exclOwnerR].name : "#" + pub.exclOwnerR, Mathf.CeilToInt(pub.exclLeftR));
                    if (pub.exclOwnerB >= 0 && pub.exclLeftB > 0f && pub.exclOwnerB != _myId)
                        blB = Loc.F("war_excl_locked_btn", pub.players != null && pub.exclOwnerB < pub.players.Length && pub.players[pub.exclOwnerB] != null
                                   ? pub.players[pub.exclOwnerB].name : "#" + pub.exclOwnerB, Mathf.CeilToInt(pub.exclLeftB));

                    int bfs = Fs(bh, 0.34f, 16, 24);
                    float by = r.y + (rowH - bh) * 0.5f;
                    var rr = new Rect(bx1, by, bw, bh);
                    var rb = new Rect(bx2, by, bw, bh);
                    if (Ui.Button(rr, Loc.Get("red") + " " + ceilR + "G" + (hotR ? " ★" : ""), 1, blR, bfs))
                    { Cmd(f, "list", it.id, 0, ceilR); SfxBank.Play("sfx_click"); }
                    if (hotR) Ui.Border(rr, 3f, Ui.Gold);   // 急需：金色描邊（畫在按鈕之後才不會被蓋掉）
                    if (Ui.Button(rb, Loc.Get("blue") + " " + ceilB + "G" + (hotB ? " ★" : ""), 1, blB, bfs))
                    { Cmd(f, "list", it.id, 1, ceilB); SfxBank.Play("sfx_click"); }
                    if (hotB) Ui.Border(rb, 3f, Ui.Gold);
                    y += rowH + 6f;
                }
            }

            // 分頁列（同時是「為什麼價格會變」的提示）
            float py = a.yMax - 44f;
            if (pages > 1)
            {
                if (Ui.Button(new Rect(a.x, py, 100f, 44f), "<", 0, null, 26)) Page--;
                if (Page < 0) Page = pages - 1;
                if (Page >= pages) Page = 0;
                Ui.Label(new Rect(a.x + 108f, py, 160f, 44f), (Page + 1) + " / " + pages, 22, Ui.Dim);
                if (Ui.Button(new Rect(a.x + 272f, py, 100f, 44f), ">", 0, null, 26)) Page++;
                if (Page < 0) Page = pages - 1;
                if (Page >= pages) Page = 0;
            }
            else if (free.Count > 0)
            {
                Ui.Label(new Rect(a.x, py, a.width, 44f),
                    Loc.En ? "The more desperate they are, the more they pay" : "該國越吃緊，願付價越高",
                    Fs(44f, 0.46f, 16, 21), Ui.Dim);
            }
        }

        private static string SellerName(SimSnapshotDto pub, int id)
        {
            if (pub != null && pub.players != null && id >= 0 && id < pub.players.Length &&
                !string.IsNullOrEmpty(pub.players[id].name))
                return pub.players[id].name;
            return "P" + (id + 1);
        }

        private void DrawMarket(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv, List<OrderDto> mine, List<OrderDto> others)
        {
            int total = mine.Count + others.Count;
            Ui.PanelBox(new Rect(a.x - 6f, a.y - 6f, a.width + 12f, a.height + 12f),
                new Color(0.085f, 0.095f, 0.12f, 1f), new Color(0.18f, 0.20f, 0.26f), 1.5f);
            Ui.Label(new Rect(a.x, a.y, a.width * 0.58f, 30f), Loc.Get("market_board"), Fs(30f, 0.76f, 17, 23), Ui.Dim);
            Ui.Label(new Rect(a.x + a.width * 0.58f, a.y, a.width * 0.42f, 30f),
                Loc.Get("my_orders") + " " + pv.ordersUsed + "/" + Balance.MaxOrders,
                Fs(30f, 0.72f, 16, 22), Ui.Dim, TextAnchor.MiddleRight);

            float y = a.y + 34f;
            float listH = Mathf.Max(46f, a.yMax - y - 48f);
            int cap = FitRows(listH, 56f, 6f);
            int visible = Mathf.Max(1, Mathf.Min(total, cap));
            float rowH = Mathf.Clamp(listH / visible - 6f, 44f, 66f);
            int pages = Mathf.Max(1, Mathf.CeilToInt(total / (float)cap));
            if (PageMkt >= pages) PageMkt = 0;
            if (PageMkt < 0) PageMkt = pages - 1;

            if (total == 0)
            {
                float h = Mathf.Min(70f, listH);
                Ui.PanelBox(new Rect(a.x, y, a.width, h));
                Ui.Label(new Rect(a.x + 14, y, a.width - 28, h), Loc.Get("market_board_empty"),
                    Fs(h, 0.34f, 16, 22), Ui.Dim);
            }
            else
            {
                int start = PageMkt * cap;
                int end = Mathf.Min(total, start + cap);
                for (int i = start; i < end; i++)
                {
                    bool isMine = i < mine.Count;
                    OrderDto o = isMine ? mine[i] : others[i - mine.Count];
                    var r = new Rect(a.x, y, a.width, rowH);
                    Ui.PanelBox(r, isMine ? new Color(0.16f, 0.16f, 0.12f) : new Color(0.11f, 0.12f, 0.16f),
                        isMine ? Ui.Gold : Ui.Line, isMine ? 2f : 1.5f);

                    int fs = Fs(rowH, 0.40f, 15, 22);
                    float pad = 10f;
                    float cancelW = isMine ? Mathf.Clamp(a.width * 0.17f, 84f, 130f) : 0f;
                    float ageW = Mathf.Clamp(a.width * 0.09f, 48f, 80f);
                    float priceW = Mathf.Clamp(a.width * 0.15f, 64f, 130f);
                    float facW = Mathf.Clamp(a.width * 0.12f, 50f, 110f);
                    float sellerW = Mathf.Clamp(a.width * 0.20f, 70f, 180f);
                    float nameW = Mathf.Max(64f, a.width - pad * 2f - cancelW - ageW - priceW - facW - sellerW - 20f);

                    float x = r.x + pad;
                    Ui.Label(new Rect(x, r.y, nameW, rowH), Loc.Blueprint(o.bp), fs, Ui.TextCol); x += nameW + 4f;
                    Ui.Label(new Rect(x, r.y, facW, rowH), Loc.Faction(o.faction), fs, Ui.FactionColor(o.faction)); x += facW;
                    Ui.Label(new Rect(x, r.y, priceW, rowH), o.price + "G", fs, Ui.Gold); x += priceW;
                    Ui.Label(new Rect(x, r.y, sellerW, rowH), isMine ? (Loc.En ? "(me)" : "我") : SellerName(pub, o.seller), fs, Ui.Dim);
                    Ui.Label(new Rect(r.xMax - pad - cancelW - ageW, r.y, ageW, rowH), Mathf.FloorToInt(o.age) + "s",
                        fs, Ui.Dim, TextAnchor.MiddleRight);
                    if (isMine && Ui.Button(new Rect(r.xMax - pad - cancelW, r.y + 4f, cancelW, rowH - 8f),
                            Loc.Get("cancel_order"), 0, null, Fs(rowH, 0.36f, 15, 22)))
                        Cmd(f, "cancel", o.id);
                    y += rowH + 6f;
                }
            }

            float py2 = a.yMax - 44f;
            if (pages > 1)
            {
                if (Ui.Button(new Rect(a.x, py2, 100f, 44f), "<", 0, null, 26)) PageMkt--;
                if (PageMkt < 0) PageMkt = pages - 1;
                if (PageMkt >= pages) PageMkt = 0;
                Ui.Label(new Rect(a.x + 108f, py2, 160f, 44f), (PageMkt + 1) + " / " + pages, 22, Ui.Dim);
                if (Ui.Button(new Rect(a.x + 272f, py2, 100f, 44f), ">", 0, null, 26)) PageMkt++;
                if (PageMkt < 0) PageMkt = pages - 1;
                if (PageMkt >= pages) PageMkt = 0;
            }
        }

        private string PowText(int p)
        {
            if (p >= 2) return "★★ " + Loc.Get("power_high");
            if (p == 1) return "★ " + Loc.Get("power_mid");
            return "☆ " + Loc.Get("power_low");
        }

        // ---------------------------------------------------------------- 債券
        private void DrawBonds(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv)
        {
            bool spy = pv.spyRemain > 0f && pv.spyTarget >= 0;
            float spyH = spy ? 36f : 0f;
            float skillsH = Mathf.Clamp(a.height * 0.30f, 112f, 176f) + spyH;
            float cardsAreaH = Mathf.Max(160f, a.height - skillsH - 10f);

            bool side = !Ui.Portrait && a.width > a.height * 1.6f;
            float cardCap = side ? 300f : 340f;
            float cardH = side
                ? Mathf.Min(cardsAreaH, cardCap)
                : Mathf.Min((cardsAreaH - 10f) * 0.5f, cardCap);
            float cardW = side ? (a.width - 14f) * 0.5f : a.width;
            float cardsUsed = side ? cardH : cardH * 2f + 10f;

            // 先算完整塊的高度，再整體垂直置中（下方不會留下一條詭異的黑帶）
            float noteH = Mathf.Min(30f, Mathf.Max(0f, a.height - cardsUsed - skillsH - 20f));
            float bh = Mathf.Clamp(skillsH - spyH - 44f, 48f, 96f);
            float totalH = cardsUsed + noteH + 8f + 36f + bh + spyH;
            float top = a.y + Mathf.Max(0f, (a.height - totalH) * 0.5f);

            BondCard(f, new Rect(a.x, top, cardW, cardH), pub, pv, 0, pub.bondRs, pub.bondR);
            if (side)
                BondCard(f, new Rect(a.x + cardW + 14f, top, cardW, cardH), pub, pv, 1, pub.bondBs, pub.bondB);
            else
                BondCard(f, new Rect(a.x, top + cardH + 10f, cardW, cardH), pub, pv, 1, pub.bondBs, pub.bondB);

            float y = top + cardsUsed;
            if (noteH > 0f)
            {
                Ui.Label(new Rect(a.x, y, a.width, noteH), Loc.F("bond_payout", Balance.BondPayout),
                    Fs(noteH, 0.62f, 16, 21), Ui.Dim, TextAnchor.MiddleCenter);
                y += noteH;
            }
            y += 8f;

            Ui.Label(new Rect(a.x, y, a.width * 0.5f, 34f), Loc.Get("skills"), Fs(34f, 0.72f, 18, 24), Ui.Gold);
            y += 36f;
            float bw = (a.width - 20f) / 3f;
            int bfs = Fs(bh, 0.28f, 16, 23);
            string cd = pv.sabotageCdRemain > 0 ? Loc.F("skill_cd", Mathf.CeilToInt(pv.sabotageCdRemain)) : null;
            string b1 = cd ?? (pv.cash < Balance.CostInspector ? Loc.Get("not_enough_cash") : null);
            string b2 = cd ?? (pv.cash < Balance.CostSpy ? Loc.Get("not_enough_cash") : null);
            string b3 = cd ?? (pv.cash < Balance.CostRumor ? Loc.Get("not_enough_cash") : null);

            if (Ui.Button(new Rect(a.x, y, bw, bh), Loc.F("skill_inspector", Balance.CostInspector), 0, b1, bfs))
            { PickTargetSkill = 0; Ui.Toast(Loc.Get("pick_target")); }
            if (Ui.Button(new Rect(a.x + bw + 10f, y, bw, bh), Loc.F("skill_spy", Balance.CostSpy), 0, b2, bfs))
            { PickTargetSkill = 1; Ui.Toast(Loc.Get("pick_target")); }
            if (Ui.Button(new Rect(a.x + (bw + 10f) * 2f, y, bw, bh), Loc.F("skill_rumor", Balance.CostRumor), 0, b3, bfs))
            { PickTargetSkill = 2; Ui.Toast(Loc.Get("pick_target")); }

            if (spy)
                Ui.Label(new Rect(a.x, y + bh + 2f, a.width, spyH - 2f),
                    Loc.F("spy_result", "P" + (pv.spyTarget + 1), pv.spyR, pv.spyB), Fs(spyH, 0.60f, 16, 22), Ui.Gold);
        }

        private void BondCard(GameFlow f, Rect r, SimSnapshotDto pub, PrivDto pv, int faction, int shown, int real)
        {
            Ui.PanelBox(r, new Color(0.12f, 0.14f, 0.19f), faction == 0 ? Ui.Red : Ui.Blue, 2.5f);
            float pad = 14f;
            bool en = Loc.En;

            // 右側：2 欄 × 2 列按鈕，垂直置中
            float bw = Mathf.Clamp(r.width * 0.19f, 92f, 168f);
            float bh = Mathf.Clamp((r.height - pad * 3f) * 0.5f, 40f, 74f);
            float bx2 = r.xMax - pad - bw;
            float bx1 = bx2 - bw - 10f;
            float byTop = r.y + (r.height - (bh * 2f + 10f)) * 0.5f;

            // 左側文字：3 段等高，字級跟著段高走
            float textW = Mathf.Max(110f, bx1 - r.x - pad - 14f);
            float bandH = (r.height - pad * 2f) / 3f;
            string priceText = shown + "G";
            if (shown != real) priceText = shown + "G (" + (en ? "rumor" : "謠言") + ")";
            int sellPrice = Mathf.RoundToInt(real * (float)Balance.BondSellRatio);

            float y = r.y + pad;
            Ui.Label(new Rect(r.x + pad, y, textW, bandH), Loc.Get(faction == 0 ? "bond_red" : "bond_blue"),
                Fs(bandH, 0.62f, 19, 32), Ui.FactionColor(faction));
            y += bandH;
            Ui.Label(new Rect(r.x + pad, y, textW * 0.56f, bandH), priceText, Fs(bandH, 0.62f, 19, 32), Ui.Gold);
            Ui.Label(new Rect(r.x + pad + textW * 0.56f, y, textW * 0.44f, bandH),
                (en ? "sell " : "賣出 ") + sellPrice + "G", Fs(bandH, 0.42f, 15, 22), Ui.Dim, TextAnchor.MiddleRight);
            y += bandH;
            Ui.Label(new Rect(r.x + pad, y, textW, bandH), Loc.Get("hold") + " " + pv.bonds[faction] + " / " + pv.caps[faction],
                Fs(bandH, 0.52f, 17, 26), Ui.TextCol);

            string noCap = pv.bonds[faction] >= pv.caps[faction] ? Loc.Get("bond_locked") : null;
            string noCash = pv.cash < real ? Loc.Get("not_enough_cash") : null;
            string noBond = pv.bonds[faction] <= 0 ? Loc.Get("bond_locked") : null;
            int bfs = Fs(bh, 0.40f, 16, 24);

            if (Ui.Button(new Rect(bx1, byTop, bw, bh), en ? "Sell 1" : "賣 1", 0, noBond, bfs))
            { Cmd(f, "bond_sell", faction, 1); SfxBank.Play("sfx_coins"); }
            if (Ui.Button(new Rect(bx1, byTop + bh + 10f, bw, bh), en ? "Sell all" : "全賣", 0, noBond, bfs))
            { Cmd(f, "bond_sell", faction, pv.bonds[faction]); SfxBank.Play("sfx_coins"); }
            if (Ui.Button(new Rect(bx2, byTop, bw, bh), "＋1", 1, noCap ?? noCash, bfs))
            { Cmd(f, "bond_buy", faction, 1); SfxBank.Play("sfx_coins"); }
            if (Ui.Button(new Rect(bx2, byTop + bh + 10f, bw, bh), "＋5", 1, noCap ?? noCash, bfs))
            { Cmd(f, "bond_buy", faction, 5); SfxBank.Play("sfx_coins"); }
        }

        // ====================================================================
        //  第五個頁籤：戰局（v2.5 戰爭市場，規格 v2.5_WarMarket.md §8.2）
        //  版面：① 選國（含該國狀態）② 拍賣條（有才佔位）③ 分頁＋三列
        //  注意：六個動作（3 注資 + 3 破壞）在直式塞不下，所以分兩頁，
        //        一次只顯示三列（§13.3 通則 4：清單一定要有分頁或上限）。
        // ====================================================================
        private void DrawWarMarket(GameFlow f, Rect a, SimSnapshotDto pub, PrivDto pv)
        {
            float gap = 10f;

            // ① 選國＋該國狀態
            float sideH = Mathf.Clamp(a.height * 0.24f, 86f, 140f);
            DrawWarSidePicker(f, new Rect(a.x, a.y, a.width, sideH), pub, pv);
            float y = a.y + sideH + gap;

            // ② 拍賣條
            if (pub.exclAucRemain > 0f)
            {
                float aucH = Mathf.Clamp(a.height * 0.22f, 116f, 140f);
                DrawExclAuction(f, new Rect(a.x, y, a.width, aucH), pub, pv);
                y += aucH + gap;
            }

            // ③ 分頁鈕
            float tabH = Mathf.Clamp(a.height * 0.12f, 42f, 60f);
            var pr = new Rect(a.x, y, a.width, tabH);
            float tbw = (pr.width - 8f) * 0.5f;
            for (int i = 0; i < 2; i++)
            {
                bool on = (_warPage ? 1 : 0) == i;
                var br = new Rect(pr.x + i * (tbw + 8f), pr.y, tbw, pr.height);
                Ui.Rect(br, on ? Ui.PanelLight : new Color(0.12f, 0.13f, 0.17f));
                Ui.Border(br, on ? 3f : 1.5f, on ? Ui.Gold : Ui.Line);
                Ui.Label(br, Loc.Get(i == 0 ? "fund_title" : "wsab_title"), Fs(br.height, 0.42f, 17, 26),
                    on ? Ui.Gold : Ui.Dim, TextAnchor.MiddleCenter);
                if (GUI.Button(br, GUIContent.none, GUIStyle.none)) { _warPage = i == 1; SfxBank.Play("sfx_click"); }
            }
            y += tabH + 8f;

            // ④ 三列（先量可用高度再分配，多出來的高度垂直居中，不留一條黑帶 —— §13.3 通則 5）
            float listH = Mathf.Max(140f, a.yMax - y);
            float rowH = Mathf.Clamp((listH - gap * 2f) / 3f, 52f, 170f);
            float usedH = rowH * 3f + gap * 2f;
            float y0 = y + Mathf.Max(0f, (listH - usedH) * 0.5f);
            for (int i = 0; i < 3; i++)
                DrawWarRow(f, new Rect(a.x, y0 + i * (rowH + gap), a.width, rowH), pub, pv, i);
        }

        /// <summary>選國：左紅右藍，按鈕上直接寫該國現在的狀態（注資／被破壞／被包場）。</summary>
        private void DrawWarSidePicker(GameFlow f, Rect r, SimSnapshotDto pub, PrivDto pv)
        {
            float w = (r.width - 10f) * 0.5f;
            for (int i = 0; i < 2; i++)
            {
                var br = new Rect(r.x + i * (w + 10f), r.y, w, r.height);
                bool on = WarSide == i;
                Color accent = Ui.FactionColor(i);
                Ui.PanelBox(br, on ? new Color(0.16f, 0.17f, 0.22f) : Ui.Panel, on ? accent : Ui.Line, on ? 3f : 1.5f);

                float band = br.height / 3f;
                Ui.Label(new Rect(br.x + 12, br.y + 2, br.width - 24, band),
                    Loc.Faction(i), Fs(band, 0.62f, 18, 30), accent);
                Ui.Label(new Rect(br.x + 12, br.y + band, br.width - 24, band * 2f),
                    WarSideStatusText(pub, i), Fs(band, 0.5f, 15, 22), Ui.Dim, TextAnchor.UpperLeft);
                if (GUI.Button(br, GUIContent.none, GUIStyle.none)) { WarSide = i; SfxBank.Play("sfx_click"); }
            }
        }

        private string WarSideStatusText(SimSnapshotDto pub, int faction)
        {
            var lines = new List<string>();
            int fi = faction == 0 ? pub.fundItemR : pub.fundItemB;
            float fl = faction == 0 ? pub.fundLeftR : pub.fundLeftB;
            if (fi >= 0 && fl > 0f) lines.Add("＋" + Loc.FundItem(fi) + " " + Mathf.CeilToInt(fl) + "s");
            int wi = faction == 0 ? pub.wsabItemR : pub.wsabItemB;
            float wl = faction == 0 ? pub.wsabLeftR : pub.wsabLeftB;
            if (wi >= 0 && wl > 0f) lines.Add("－" + Loc.WSabItem(wi) + " " + Mathf.CeilToInt(wl) + "s");
            int owner = faction == 0 ? pub.exclOwnerR : pub.exclOwnerB;
            float el = faction == 0 ? pub.exclLeftR : pub.exclLeftB;
            if (owner >= 0 && el > 0f)
            {
                if (owner == _myId) lines.Add(Loc.Get("excl_own") + " " + Mathf.CeilToInt(el) + "s");
                else
                {
                    string who = (pub.players != null && owner < pub.players.Length && pub.players[owner] != null)
                                 ? pub.players[owner].name : ("#" + owner);
                    lines.Add(Loc.F("excl_by", who, Mathf.CeilToInt(el)));
                }
            }
            if (lines.Count == 0) return Loc.Get("war_no_status");
            return string.Join("\n", lines.ToArray());
        }

        /// <summary>一列：左邊寫名稱與效果，右邊是價格按鈕（按不動時把原因說出來）。</summary>
        private void DrawWarRow(GameFlow f, Rect r, SimSnapshotDto pub, PrivDto pv, int index)
        {
            bool fund = !_warPage;
            int item = index;
            int faction = WarSide;
            int cost = fund
                ? (faction == 0 ? (pub.fundCostR ?? new int[3])[item] : (pub.fundCostB ?? new int[3])[item])
                : Balance.WSabCost(item);

            string title = fund
                ? (item == Balance.FundItemMorale ? Loc.Get("fund_morale")
                   : item == Balance.FundItemFortify ? Loc.Get("fund_fortify") : Loc.Get("fund_levy"))
                : (item == Balance.WSabItemCutSupply ? Loc.Get("wsab_cut")
                   : item == Balance.WSabItemRaidArsenal ? Loc.Get("wsab_raid") : Loc.Get("wsab_guard"));
            string eff = fund
                ? (item == Balance.FundItemMorale ? Loc.Get("fund_morale_eff")
                   : item == Balance.FundItemFortify ? Loc.Get("fund_fortify_eff") : Loc.Get("fund_levy_eff"))
                : (item == Balance.WSabItemCutSupply ? Loc.Get("wsab_cut_eff")
                   : item == Balance.WSabItemRaidArsenal ? Loc.Get("wsab_raid_eff") : Loc.Get("wsab_guard_eff"));

            Ui.PanelBox(r);
            float pad = 12f;
            float bw = Mathf.Clamp(r.width * 0.28f, 120f, 240f);
            float bh = Mathf.Clamp(r.height - pad * 2f, 40f, 76f);
            float tx = r.x + pad;
            float tw = Mathf.Max(120f, r.xMax - pad - bw - 10f - tx);
            float band = r.height / 2f;

            // 兩種頁面共用同一個「選國」，所以它的意思必須一致：**選中的那一國就是這一列作用的對象**。
            // （注資＝給它錢；破壞＝打它。不要做成「破壞打另一國」，家人會按錯。）
            string target = Loc.Faction(faction);
            Ui.Label(new Rect(tx, r.y + 2, tw, band), title + "　" + Loc.F("war_target", target),
                Fs(band, 0.6f, 17, 28), fund ? Ui.Gold : Ui.Red);
            Ui.Label(new Rect(tx, r.y + band, tw, band), eff, Fs(band, 0.5f, 14, 21), Ui.Dim);

            string block = null;
            if (Balance.MatchDuration - pub.t <= Balance.WarMarketLockout) block = Loc.Get("war_too_late");
            else if (fund && pv.fundCdRemain > 0.05f) block = Loc.F("skill_cd_sec", Mathf.CeilToInt(pv.fundCdRemain));
            else if (!fund && pv.wsabCdRemain > 0.05f) block = Loc.F("skill_cd_sec", Mathf.CeilToInt(pv.wsabCdRemain));
            else if (pv.cash < cost) block = Loc.Get("not_enough_cash");

            var br = new Rect(r.xMax - pad - bw, r.y + (r.height - bh) * 0.5f, bw, bh);
            if (Ui.Button(br, cost + "G", fund ? 0 : 1, block, Fs(bh, 0.42f, 17, 26)))
            {
                if (fund) Cmd(f, "fund", faction, item, 0);
                else Cmd(f, "wsab", item, faction, 0);
                SfxBank.Play(fund ? "sfx_horn" : "sfx_boom");
            }
        }

        /// <summary>
        /// 獨家供應權拍賣：一次拍「紅國」「藍國」兩個標的。
        /// 手機不能打字，所以出價是固定的三檔（底價 / +100 / +200），不用輸入框（v2.4 的教訓）。
        /// </summary>
        private void DrawExclAuction(GameFlow f, Rect r, SimSnapshotDto pub, PrivDto pv)
        {
            Ui.Rect(r, new Color(0.26f, 0.20f, 0.06f, 0.98f));
            Ui.Border(r, 3f, Ui.Gold);
            float pad = 12f;

            // 標題列（固定高度）＋按鈕列（剩下的高度）—— 兩塊不准互相重疊。
            float headH = Mathf.Clamp(r.height * 0.40f, 40f, 54f);
            Ui.Label(new Rect(r.x + pad, r.y + 2, r.width * 0.55f, headH), Loc.F("excl_auction", Mathf.CeilToInt(pub.exclAucRemain)),
                Fs(headH, 0.62f, 18, 26), Ui.Gold);
            Ui.Label(new Rect(r.x + r.width * 0.55f, r.y + 2, r.width * 0.45f - pad, headH),
                Loc.F("excl_floor", pub.exclAucMin), Fs(headH, 0.5f, 15, 22), Ui.Dim, TextAnchor.MiddleRight);

            float rowY = r.y + headH;
            float rowH = Mathf.Clamp(r.yMax - rowY - pad, 40f, 66f);
            float w = (r.width - pad * 2f - 10f) * 0.5f;
            float labelW = Mathf.Clamp(w * 0.22f, 70f, 130f);

            for (int i = 0; i < 2; i++)
            {
                float hx = r.x + pad + i * (w + 10f);
                // ★ 一定要寫出這是哪一國的標的，否則 6 顆按鈕分不出左邊還右邊（第一次截圖就是這樣）
                Ui.Label(new Rect(hx, rowY, labelW, rowH), Loc.Faction(i),
                    Fs(rowH, 0.46f, 16, 24), Ui.FactionColor(i));

                int myBid = i == 0 ? pv.exclMyBidR : pv.exclMyBidB;
                int owner = i == 0 ? pub.exclOwnerR : pub.exclOwnerB;
                var area = new Rect(hx + labelW, rowY, w - labelW, rowH);

                if (myBid > 0 || owner >= 0)
                {
                    string txt = myBid > 0 ? Loc.F("excl_mine", myBid) : Loc.Get("excl_own");
                    Ui.Label(area, txt, Fs(rowH, 0.42f, 15, 22), Ui.Gold, TextAnchor.MiddleLeft);
                    continue;
                }

                float bw = (area.width - 12f) / 3f;
                for (int k = 0; k < 3; k++)
                {
                    int price = Balance.ExclBasePrice + k * 100;
                    var b = new Rect(area.x + k * (bw + 6f), area.y, bw, area.height);
                    if (Ui.Button(b, price + "G", 1, pv.cash < price ? Loc.Get("not_enough_cash") : null, Fs(rowH, 0.42f, 15, 22)))
                    {
                        Cmd(f, "exbid", i, price, 0);
                        SfxBank.Play("sfx_bid");
                    }
                }
            }
        }


        /// <summary>暗標急單自成一列（不再浮在操作台上遮住按鈕）。</summary>
        private float SealedRowHeight(SimSnapshotDto pub)
        {
            if (pub == null || pub.sealedActive != 1) return 0f;
            return Ui.Portrait ? 156f : 104f;
        }

        private void DrawSealedRow(GameFlow f, SimSnapshotDto pub, Rect row)
        {
            if (BidEvent != pub.sealedEventId)
            {
                BidEvent = pub.sealedEventId;
                BidInput = pub.sealedBudget;
            }
            var r = new Rect(row.x + 12, row.y + 4, row.width - 24, row.height - 8);
            Ui.Rect(r, new Color(0.30f, 0.22f, 0.06f, 0.98f));
            Ui.Border(r, 3f, Ui.Gold);

            bool portrait = Ui.Portrait;
            float textW = portrait ? r.width - 28f : r.width * 0.50f;
            Ui.Label(new Rect(r.x + 14, r.y + 4, textW, 44f), Loc.Get("sealed_title"), portrait ? 28 : 25, Ui.Gold);
            Ui.Label(new Rect(r.x + 14, r.y + (portrait ? 46f : 44f), textW, 34f),
                Loc.F("sealed_desc", Loc.Faction(pub.sealedFaction), pub.sealedQty,
                    Loc.Blueprint(pub.sealedBp), pub.sealedBudget, Mathf.CeilToInt(pub.sealedRemain)),
                portrait ? 23 : 21, Ui.TextCol);

            var pv = f.Priv;
            bool submitted = pv != null && pv.sealedSubmittedEvent == pub.sealedEventId;
            int have = 0;
            var ids = new List<int>();
            if (pv != null && pv.items != null)
                for (int i = 0; i < pv.items.Length; i++)
                    if (pv.items[i].bp == pub.sealedBp && pv.items[i].state == 0 && ids.Count < pub.sealedQty)
                    { ids.Add(pv.items[i].id); have++; }

            string block = submitted ? Loc.Get("sealed_submitted")
                : (have < pub.sealedQty ? Loc.Get("no_items") : null);

            if (portrait)
            {
                // 直式：控制列放在第二列，寬度足夠不會互相壓到
                float by = r.yMax - 62f;
                float bw = 118f, gap = 8f;
                if (Ui.Button(new Rect(r.x + 14, by, bw, 52f), "−50", 0, null, 24)) BidInput = Mathf.Max(1, BidInput - 50);
                if (Ui.Button(new Rect(r.x + 14 + bw + gap, by, bw, 52f), "+50", 0, null, 24)) BidInput = Mathf.Min(pub.sealedBudget, BidInput + 50);
                float px = r.x + 14 + (bw + gap) * 2f;
                float bidW = Mathf.Clamp(r.width * 0.30f, 200f, 320f);
                Ui.Label(new Rect(px, by, r.xMax - 14 - bidW - px - 8f, 52f), BidInput + "G", 28, Ui.Gold);
                if (!submitted && Ui.Button(new Rect(r.xMax - 14 - bidW, by, bidW, 52f), Loc.Get("sealed_bid"), 1, block, 26))
                {
                    Cmd(f, "bid", pub.sealedEventId, BidInput, 0, false, ids.ToArray());
                    SfxBank.Play("sfx_click");
                }
                else if (submitted && !string.IsNullOrEmpty(block))
                    Ui.Label(new Rect(r.xMax - 14 - bidW, by, bidW, 52f), block, 20, Ui.Dim, TextAnchor.MiddleRight);
            }
            else
            {
                float bw = 108f, gap = 8f;
                float bidW = 230f;
                float cy = r.y + (r.height - 56f) * 0.5f;
                float bidX = r.xMax - 14f - bidW;
                float priceW = 200f;
                float priceX = bidX - priceW - 8f;
                float plusX = priceX - bw - gap;
                float minusX = plusX - bw - gap;

                if (Ui.Button(new Rect(minusX, cy, bw, 56f), "−50", 0, null, 24)) BidInput = Mathf.Max(1, BidInput - 50);
                if (Ui.Button(new Rect(plusX, cy, bw, 56f), "+50", 0, null, 24)) BidInput = Mathf.Min(pub.sealedBudget, BidInput + 50);
                Ui.Label(new Rect(priceX, cy, priceW, 56f), BidInput + "G", 28, Ui.Gold);
                if (!submitted && Ui.Button(new Rect(bidX, cy, bidW, 56f), Loc.Get("sealed_bid"), 1, block, 26))
                {
                    Cmd(f, "bid", pub.sealedEventId, BidInput, 0, false, ids.ToArray());
                    SfxBank.Play("sfx_click");
                }
                else if (submitted && !string.IsNullOrEmpty(block))
                    Ui.Label(new Rect(bidX, cy, bidW, 56f), block, 20, Ui.Dim, TextAnchor.MiddleRight);
            }
        }

        private void DrawSprintNotice(SimSnapshotDto pub, float battleH)
        {
            float remain = (float)(Balance.MatchDuration - pub.t);
            if (remain > Balance.FinalSprintWarning) return;
            var r = new Rect(0, battleH - 46f, Ui.VW, 42f);
            string txt = Loc.Get("sprint") + "　" + (Loc.En ? "inventory is not scored" : Loc.Get("inventory_no_score"));
            Ui.Rect(r, new Color(0.5f, 0.1f, 0.1f, 0.75f));
            Ui.Label(r, txt, 26, Color.white, TextAnchor.MiddleCenter);
        }

        // ====================================================================
        //  v2.7 隱藏個人任務：三張卡的進度面板（只有自己看得到）
        // ====================================================================
        private static Color MissionTierColor(int tier)
        {
            if (tier >= 3) return new Color(0.92f, 0.36f, 0.34f);
            if (tier == 2) return new Color(0.92f, 0.76f, 0.30f);
            return new Color(0.46f, 0.82f, 0.52f);
        }

        private static string MissionTargetName(SimSnapshotDto pub, int target)
        {
            if (target < 0) return null;
            if (target <= 1) return Loc.Faction(target);
            if (pub != null && pub.players != null)
                for (int i = 0; i < pub.players.Length; i++)
                    if (pub.players[i].id == target) return pub.players[i].name;
            return null;
        }

        private void DrawMissionPanel(GameFlow f, SimSnapshotDto pub)
        {
            if (!MissionPanelOpen) return;
            var pv = f.Priv;
            if (pv == null) { MissionPanelOpen = false; return; }

            var ms = pv.missions;
            int n = ms == null ? 0 : ms.Length;

            Ui.Shade(0.70f);
            float w = Mathf.Min(Ui.VW - 50, 880);
            float rowH = Mathf.Clamp((Ui.VH - 300) / 3f, 92f, 148f);
            float h = Mathf.Min(Ui.VH - 90, 156 + Mathf.Max(1, n) * (rowH + 12) + 92);
            var r = new Rect((Ui.VW - w) * 0.5f, (Ui.VH - h) * 0.5f, w, h);
            Ui.PanelBox(r, new Color(0.13f, 0.12f, 0.17f), Ui.Gold, 3f);

            Ui.Label(new Rect(r.x + 20, r.y + 12, w - 40, 52), Loc.Get("ms_panel"), 34, Ui.Gold);
            Ui.Label(new Rect(r.x + 20, r.y + 66, w - 40, 34), Loc.Get("ms_hint"), 22, Ui.Dim);

            float y = r.y + 110;
            if (n == 0)
            {
                Ui.Label(new Rect(r.x + 20, y, w - 40, 60), Loc.Get("ms_none"), 26, Ui.Dim);
            }
            for (int i = 0; i < n; i++)
            {
                var m = ms[i];
                var row = new Rect(r.x + 20, y, w - 40, rowH);
                Ui.PanelBox(row, Ui.Panel, MissionTierColor(m.tier), 2f);

                // 左側色條（難度）
                Ui.Rect(new Rect(row.x, row.y, 8, row.height), MissionTierColor(m.tier));

                int reward = Balance.MissionReward(m.tier);
                float pad = 18f;
                string title = Loc.MissionName(m.id) + "   " + Ui.Money(reward) + "G";
                Ui.Label(new Rect(row.x + 8 + pad, row.y + 8, row.width - 16 - pad, rowH * 0.28f),
                         title, Fs(rowH * 0.28f, 0.74f, 20, 30), MissionTierColor(m.tier));

                string cond = Loc.MissionCond(m.id, m.need, m.need2, m.target, MissionTargetName(pub, m.target));
                Ui.Label(new Rect(row.x + 8 + pad, row.y + rowH * 0.34f, row.width - 16 - pad, rowH * 0.24f),
                         cond, Fs(rowH * 0.24f, 0.70f, 17, 24), Ui.TextCol);

                // 進度條（✅ 卡才有意義；🎲 卡顯示「看最後結果」）
                float by = row.y + rowH * 0.66f;
                float bh = Mathf.Clamp(rowH * 0.20f, 12f, 24f);
                string tag;
                float ratio;
                if (m.locked)
                {
                    ratio = m.need <= 0 ? 1f : Mathf.Clamp01((float)m.cur / m.need);
                    tag = m.cur + " / " + m.need + (m.done ? "  ✓" : "");
                }
                else
                {
                    ratio = m.done ? 1f : 0f;
                    tag = Loc.Get("ms_gamble_tag") + (m.done ? "  ✓" : "");
                }
                var bar = new Rect(row.x + 8 + pad, by, row.width - 16 - pad - 150, bh);
                Ui.Rect(bar, new Color(0.16f, 0.17f, 0.22f));
                Ui.Rect(new Rect(bar.x, bar.y, bar.width * ratio, bar.height),
                        m.done ? Ui.Gold : MissionTierColor(m.tier));
                Ui.Border(bar, 1f, Ui.Line);
                Ui.Label(new Rect(bar.xMax + 10, by - 4, 140, bh + 8), tag, Fs(bh, 0.78f, 15, 20),
                         m.done ? Ui.Gold : Ui.Dim);

                y += rowH + 12;
            }

            if (Ui.Button(new Rect(r.x + 20, r.yMax - 74, 220, 56), Loc.Get("close"), 1, null, 26))
                MissionPanelOpen = false;
        }

        private void DrawPickTargetOverlay(GameFlow f, SimSnapshotDto pub)
        {
            if (PickTargetSkill < 0) return;
            Ui.Shade(0.65f);
            float w = Mathf.Min(Ui.VW - 60, 760);
            float h = Mathf.Min(Ui.VH - 80, 130 + pub.players.Length * 96);
            var r = new Rect((Ui.VW - w) * 0.5f, (Ui.VH - h) * 0.5f, w, h);
            Ui.PanelBox(r, new Color(0.13f, 0.12f, 0.16f), Ui.Gold, 3f);
            string title = PickTargetSkill == 0 ? "skill_inspector" : (PickTargetSkill == 1 ? "skill_spy" : "skill_rumor");
            Ui.Label(new Rect(r.x + 16, r.y + 10, w - 32, 48), Loc.Get("pick_target") + " — " + Loc.Get(title), 28, Ui.Gold);

            float y = r.y + 66;
            for (int i = 0; i < pub.players.Length; i++)
            {
                var p = pub.players[i];
                if (p.id == f.MyId) continue;
                var pr = new Rect(r.x + 16, y, w - 32, 84);
                Ui.PanelBox(pr, Ui.PanelLight);
                string label = p.name + (p.shield > 0 ? (Loc.En ? "  (shield)" : "  （護盾）") : "") + (Loc.En ? "" : "  （" + Ui.Money(p.cash) + "G）");
                Ui.Label(new Rect(pr.x + 16, pr.y, pr.width - 200, 84), label, 26, p.shield > 0 ? Ui.Dim : Ui.TextCol);
                string block = p.shield > 0 ? Loc.Get("shielded") : null;

                if (PickTargetSkill == 2)
                {
                    // 謠言：針對陣營，兩個按鈕
                    if (Ui.Button(new Rect(pr.xMax - 320, pr.y + 12, 150, 60), Loc.Get("red"), 0, block, 24))
                    { Cmd(f, "sabotage", 2, p.id, 0); PickTargetSkill = -1; }
                    if (Ui.Button(new Rect(pr.xMax - 160, pr.y + 12, 150, 60), Loc.Get("blue"), 0, block, 24))
                    { Cmd(f, "sabotage", 2, p.id, 1); PickTargetSkill = -1; }
                }
                else
                {
                    if (Ui.Button(new Rect(pr.xMax - 170, pr.y + 12, 158, 60), Loc.Get("ok"), 1, block, 26))
                    { Cmd(f, "sabotage", PickTargetSkill, p.id, 0); PickTargetSkill = -1; }
                }
                y += 92;
            }
            if (Ui.Button(new Rect(r.x + 16, r.yMax - 62, 180, 50), Loc.Get("cancel"), 0, null, 24)) PickTargetSkill = -1;
        }

        // ====================================================================
        //  結算
        // ====================================================================
        private void DrawResult(GameFlow f)
        {
            var pub = f.Pub;
            // 背景保留最後的戰場，淡掉之後比較有「打完一仗」的感覺
            float battleH = Ui.VH * (Ui.Portrait ? 0.265f : 0.285f);
            if (pub != null) BattleView.Draw(new Rect(0, 0, Ui.VW, battleH), pub, f.Fx, Time.unscaledTime);
            else Ui.Rect(new Rect(0, 0, Ui.VW, Ui.VH), Ui.Bg);
            Ui.Shade(0.80f);
            float w = Mathf.Min(Ui.VW - 40, 1000);
            float h = Mathf.Min(Ui.VH - 60, 130 + (pub != null && pub.players != null ? pub.players.Length * 136 : 0) + 190);
            var r = new Rect((Ui.VW - w) * 0.5f, (Ui.VH - h) * 0.5f, w, h);
            Ui.PanelBox(r, new Color(0.11f, 0.12f, 0.16f), Ui.Gold, 3f);

            string head;
            if (pub == null) head = Loc.Get("result");
            else if (pub.winner >= 0) head = Loc.F("winner_castle", Loc.Faction(pub.winner));
            else head = Loc.Get("winner_timeout");
            Ui.Label(new Rect(r.x + 16, r.y + 14, w - 32, 62), head, 38, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Label(new Rect(r.x + 16, r.y + 76, w - 32, 40),
                Loc.F("wealth_formula", Balance.BondPayout), 24, Ui.Dim, TextAnchor.MiddleCenter);

            float y = r.y + 118;
            if (pub != null && pub.ranking != null && pub.players != null)
            {
                for (int i = 0; i < pub.ranking.Length; i++)
                {
                    int pid = pub.ranking[i];
                    if (pid < 0 || pid >= pub.players.Length) continue;
                    var p = pub.players[pid];
                    var row = new Rect(r.x + 20, y, w - 40, 128);
                    bool me = pid == f.MyId;
                    Ui.PanelBox(row, me ? new Color(0.22f, 0.24f, 0.3f) : Ui.Panel, me ? Ui.Gold : Ui.Line, me ? 2.5f : 1.5f);

                    string medal = (i + 1) + ".";
                    Ui.Label(new Rect(row.x + 16, row.y + 6, 62, 110), medal, 34, Ui.Gold);
                    float leftW = row.width * 0.44f;
                    Ui.Label(new Rect(row.x + 82, row.y + 6, leftW, 46), p.name + (me ? " ★" : ""),
                            30, me ? Ui.Gold : Ui.TextCol);

                    // v2.7：三張任務卡在結算時公開（對局中它們是私密的）
                    string mline = MissionRevealLine(pub, p);
                    if (!string.IsNullOrEmpty(mline))
                    {
                        Ui.Rect(new Rect(row.x + 82, row.y + 92, row.width - 98, 30), new Color(0.16f, 0.17f, 0.22f));
                        Ui.Label(new Rect(row.x + 88, row.y + 92, row.width - 110, 30), mline, 19, Ui.Gold);
                    }

                    // 總資產要看得出來是「現金 + 債券」兩塊，不能只丟一個數字出來。
                    // 債券張數在結算時才由主機公開（p.bondWin），停戰則一律作廢。
                    int bondWin = pub.winner >= 0 ? Mathf.Max(0, p.bondWin) : 0;
                    long bondValue = (long)bondWin * Balance.BondPayout;
                    long trade = (long)p.cash + bondValue;
                    long bonus = Mathf.Max(0, p.mBonus);
                    long total = trade + bonus;
                    string cashTxt = Loc.F("res_cash", Ui.Money(p.cash));
                    string bondTxt = pub.winner < 0 ? Loc.Get("res_bonds_void")
                        : (bondWin > 0 ? Loc.F("res_bonds", Ui.Money(bondValue), bondWin) : Loc.Get("res_bonds_none"));
                    float mw = row.width * 0.50f;
                    float mx = row.xMax - mw - 16;
                    Ui.Label(new Rect(mx, row.y + 6, mw, 44), cashTxt + "+" + bondTxt, 25, Ui.Gold, TextAnchor.MiddleRight);
                    // v2.7：名次看最右邊那個「總額」＝ 交易 ＋ 任務
                    string sub = bonus > 0
                        ? Loc.Get("res_trade") + " " + Ui.Money(trade) + " + " + Loc.Get("res_mission") + " " + Ui.Money(bonus)
                          + " = " + Loc.Get("res_grand") + " " + Ui.Money(total)
                        : Loc.F("res_total", Ui.Money(total));
                    Ui.Label(new Rect(mx, row.y + 52, mw, 40), sub, 21, bonus > 0 ? Ui.Gold : Ui.Dim, TextAnchor.MiddleRight);
                    y += 136;
                }
            }

            y += 10;
            if (f.IsHost)
            {
                if (Ui.Button(new Rect(r.x + 20, y, 320, 76), Loc.Get("play_again"), 1, null, 30))
                    f.BackToLobby();
            }
            else
            {
                Ui.Label(new Rect(r.x + 20, y, w - 40, 76), Loc.Get("waiting_host"), 28, Ui.Dim, TextAnchor.MiddleLeft);
            }
        }

        /// <summary>結算時把某人的三張任務卡唸出來（對局中這些是私密的）。</summary>
        private static string MissionRevealLine(SimSnapshotDto pub, PlayerPubDto p)
        {
            if (p.mId == null || p.mId.Length == 0) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < p.mId.Length; i++)
            {
                bool got = p.mGot != null && i < p.mGot.Length && p.mGot[i] != 0;
                if (i > 0) sb.Append(" · ");
                sb.Append(Loc.MissionName(p.mId[i]));
                int target = p.mTarget != null && i < p.mTarget.Length ? p.mTarget[i] : -1;
                string tn = MissionTargetName(pub, target);
                if (!string.IsNullOrEmpty(tn) && target > 1) sb.Append("(").Append(tn).Append(")");
                sb.Append(got ? "✓" : "✕");
            }
            return sb.ToString();
        }

        private void DrawHelp(GameFlow f)
        {
            Ui.Shade(0.8f);
            float w = Mathf.Min(Ui.VW - 40, 980);
            float h = Mathf.Min(Ui.VH - 80, 760);
            var r = new Rect((Ui.VW - w) * 0.5f, (Ui.VH - h) * 0.5f, w, h);
            Ui.PanelBox(r, new Color(0.11f, 0.12f, 0.17f), Ui.Gold, 3f);
            Ui.Label(new Rect(r.x + 20, r.y + 14, w - 40, 52), Loc.Get("help"), 34, Ui.Gold);
            Ui.Label(new Rect(r.x + 20, r.y + 74, w - 40, h - 220), Loc.Get("help_body"), 26, Ui.TextCol, TextAnchor.UpperLeft);
            if (Ui.Button(new Rect(r.x + 20, r.yMax - 90, 220, 70), Loc.Get("close"), 1, null, 28)) HelpOpen = false;
            if (Ui.Button(new Rect(r.xMax - 240, r.yMax - 90, 220, 70), Loc.Get("lang"), 0, null, 28)) Loc.Toggle();
        }

        // ====================================================================
        private static void Cmd(GameFlow f, string cmd, int i1 = 0, int i2 = 0, int i3 = 0, bool b1 = false, int[] arr = null)
        {
            f.SendCommand(new CommandDto { cmd = cmd, i1 = i1, i2 = i2, i3 = i3, b1 = b1, arr = arr });
        }
    }
}
