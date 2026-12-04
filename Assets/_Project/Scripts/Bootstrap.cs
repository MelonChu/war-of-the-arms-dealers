// 唯一入口：自動在任何場景啟動（不需要手動擺物件、不需要改場景）。
// 建立相機、音效源、遊戲流程與 UI。
using Profiteer.Net;
using Profiteer.Sim;
using UnityEngine;

namespace Profiteer
{
    public class Bootstrap : MonoBehaviour
    {
        public static Bootstrap I;

        public GameFlow Flow;
        public UiGame Gui;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBoot()
        {
            if (I != null) return;
            var go = new GameObject("ProfiteerBootstrap");
            DontDestroyOnLoad(go);
            go.AddComponent<Bootstrap>();
        }

        private void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;

            // 房主視窗失焦時 Unity 會暫停主執行緒 -> 伺服器收不到指令、也不廣播。
            // 這在多人大廳是致命問題（切個視窗整場戰爭就凍住）。
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            ArtCatalog.Init();
            Ui.Init();
            SfxBank.Init(gameObject);
            EnsureCamera();

            Flow = new GameFlow();
            Gui = new UiGame();
            Gui.Boot();
            Debug.Log("[Profiteer] 啟動完成 — 版本 v1.0");
        }

        private void EnsureCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
                DontDestroyOnLoad(go);
            }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 1f);
            cam.cullingMask = 0;
        }

        private void Update()
        {
            if (Flow != null) Flow.Update(Time.deltaTime);
            // 清掉太舊的特效事件
            if (Flow != null)
            {
                float now = Time.unscaledTime;
                for (int i = Flow.Fx.Count - 1; i >= 0; i--)
                    if (now - Flow.Fx[i].time > 2.5f) Flow.Fx.RemoveAt(i);
            }
        }

        private void OnGUI()
        {
            if (Flow == null) return;
            Ui.Begin();
            Gui.Draw(Flow);
            Profiteer.Ui.ToastDraw();
        }

        // ====================================================================
        //  自動驗證模式（不影響正常遊玩）：-shot <路徑> 會自己開一局並截圖
        // ====================================================================
        private string _shotPath;
        private bool _lobbyDemo;
        private bool _aiDemo;
        private bool _aiMixDemo;

        private void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (args[i] == "-shot" && i + 1 < args.Length) _shotPath = args[i + 1];
            string joinIp = null;
            int joinHold = 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-forcetouch") TouchEdit.ForceMobile = true;
                if (args[i] == "-autohost" && i + 1 < args.Length)
                {
                    int secs = 6;
                    int.TryParse(args[i + 1], out secs);
                    StartCoroutine(AutoHostRoutine(secs));
                }
                if (args[i] == "-autojoin" && i + 1 < args.Length) joinIp = args[i + 1];
                if (args[i] == "-joinhold" && i + 1 < args.Length) int.TryParse(args[i + 1], out joinHold);
                if (args[i] == "-lobbydemo") _lobbyDemo = true;
                if (args[i] == "-aidemo") _aiDemo = true;
                if (args[i] == "-aimixdemo") _aiMixDemo = true;
            }
            // ⚠️ -lobbydemo 與 -shot 互斥：兩個協程都帶 -shot 時，DemoRoutine 會在 2.4 秒按下
            //    StartMatch，把假房間的那張截圖搶成「對局中」——第一版就是這樣拍到錯的畫面
            //    （檔名對、log 也印名單 4 人，但內容不是大廳）。所以 -lobbydemo 時只跑假房間那一支。
            if (_aiMixDemo) StartCoroutine(AiMixDemoRoutine());
            else if (joinIp != null && joinHold > 0) StartCoroutine(JoinHoldRoutine(joinIp, joinHold));
            else if (joinIp != null) StartCoroutine(AutoJoinRoutine(joinIp));
            else if (_lobbyDemo) StartCoroutine(LobbyDemoRoutine());
            else if (_aiDemo) StartCoroutine(AiDemoRoutine());
            else if (!string.IsNullOrEmpty(_shotPath)) StartCoroutine(DemoRoutine());
        }

        /// <summary>
        /// 截圖並「等到檔案真的寫完」才返回。
        /// ScreenCapture.CaptureScreenshot 有兩個坑（v2.3、v2.4 各踩一次）：
        ///  1) 它拍的是「之後某一幀」的畫面；視窗被遮住時 Unity 會把渲染節流到 1–2 fps，
        ///     所以「多等 0.8 秒」永遠不夠 → 拍到上一動（_help 是選單、_urgent_shop 是賣單）。
        ///  2) 檔案會先被「建立」才慢慢寫滿，光看 File.Exists 也不夠 →
        ///     要等檔案大小連續幾幀不再變，才代表這張圖真的寫完了。
        /// 兩招一起用，檔名才會對上當下的畫面。
        /// </summary>
        private System.Collections.IEnumerator Shot(string suffix)
        {
            string p = _shotPath.Replace(".png", suffix + ".png");
            // 先讓「已經改好的狀態」真的畫過至少一幀再拍（OnGUI 在協程恢復之後才跑）
            yield return null;
            yield return new WaitForEndOfFrame();
            try { if (System.IO.File.Exists(p)) System.IO.File.Delete(p); } catch { }
            long before = -1;
            for (int i = 0; i < 600; i++)
            {
                if (i == 0) ScreenCapture.CaptureScreenshot(p);
                long now = -1;
                try { var fi = new System.IO.FileInfo(p); if (fi.Exists) now = fi.Length; } catch { }
                if (now > 0 && now == before)
                {
                    // 大小連續兩幀不變 → 寫完了
                    Debug.Log("[Demo] 截圖 " + p + "（" + now + " bytes, Tab=" + Gui.Tab
                              + " 說明=" + (Gui.HelpOpen ? 1 : 0) + " 選單=" + (Gui.MenuOpen ? 1 : 0) + "）");
                    yield break;
                }
                before = now;
                yield return null;
            }
            Debug.LogWarning("[Demo] 截圖等不到檔案寫完：" + p);
        }

        private void DemoCmd(string cmd, int i1, int i2, bool b1 = false)
        {
            Flow.SendCommand(new Profiteer.Net.CommandDto { cmd = cmd, i1 = i1, i2 = i2, b1 = b1 });
        }

        private void DemoListEverything()
        {
            if (Flow.Sim == null) return;
            var me = Flow.Sim.P(0);
            for (int i = 0; i < me.Items.Count; i++)
            {
                var it = me.Items[i];
                if (it.Owner != 0 || it.InArsenal || Flow.Sim.IsItemBusy(it.Id)) continue;
                var bp = Sim.Blueprints.Get(it.BlueprintId);
                Flow.SendCommand(new Profiteer.Net.CommandDto
                {
                    cmd = "list",
                    i1 = it.Id,
                    i2 = 0,
                    i3 = Sim.Balance.CeilingPrice(bp, Flow.Sim.Distress(Sim.Faction.Red))
                });
            }
        }

        private System.Collections.IEnumerator AutoHostRoutine(int waitSecs)
        {
            yield return new WaitForSeconds(0.8f);
            Flow.StartHost("房主");
            Debug.Log("[Test] 已開房，等待客人 " + waitSecs + " 秒");
            yield return new WaitForSeconds(waitSecs);
            Flow.StartMatch();
            Debug.Log("[Test] 對局開始，玩家數 = " + Flow.PlayerCount);
            yield return new WaitForSeconds(6f);
            Debug.Log("[Test] 房主狀態：t=" + (Flow.Pub != null ? Flow.Pub.t.ToString("F1") : "?") +
                      " 玩家數=" + Flow.PlayerCount + " 成交事件=" + Flow.Fx.Count);
            yield return new WaitForSeconds(2f);
            Application.Quit();
        }

        /// <summary>
        /// 只給截圖驗證用（-lobbydemo）：假造一個 4 人房間並拍下來，
        /// 證明「人數變多時開始戰爭按鈕沒有被推出畫面」。正常遊玩不會執行到這裡。
        /// </summary>
        private System.Collections.IEnumerator LobbyDemoRoutine()
        {
            yield return new WaitForSeconds(1.0f);
            Flow.StartHost("房主");
            yield return new WaitForSeconds(0.6f);
            Flow.DebugLobbyNames = new[] { "房主", "兩頭蛇", "走私皇后", "死神批發" };
            yield return new WaitForSeconds(0.8f);   // 等 RebuildLobby 那一輪（每 0.5 秒）吃進假名單
            if (!string.IsNullOrEmpty(_shotPath)) yield return Shot("_lobby4");
            Debug.Log("[Demo] 四人房間截圖完成，名單人數=" +
                      (Flow.Lobby != null && Flow.Lobby.names != null ? Flow.Lobby.names.Length : -1));
            yield return new WaitForSeconds(0.3f);
            Application.Quit();
        }

        /// <summary>
        /// 只給驗收用（-aidemo）：開房 → 加 3 個電腦商人 → 開局 → 讓它們自己打完整場。
        /// 全程不給玩家（座位 0）任何指令，所以畫面上任何成交都只可能來自電腦商人。
        /// 這是「AI 商人真的存在而且真的在玩」的可執行證據，不是靠讀程式碼推論。
        /// </summary>
        private System.Collections.IEnumerator AiDemoRoutine()
        {
            int lvl = 0;
            var argv = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < argv.Length; i++)
                if (argv[i] == "-ailevel" && i + 1 < argv.Length) int.TryParse(argv[i + 1], out lvl);
            if (lvl < 0 || lvl > 3) lvl = 1;

            yield return new WaitForSeconds(1.2f);
            Flow.StartHost("房主");
            yield return new WaitForSeconds(0.6f);

            Flow.AiLevel = (Profiteer.Sim.AiSkill)lvl;
            Flow.SetAiCount(3);
            yield return new WaitForSeconds(0.9f);   // 等 RebuildLobby 那一輪

            string names = "";
            if (Flow.Lobby != null && Flow.Lobby.names != null)
                for (int i = 0; i < Flow.Lobby.names.Length; i++) names += (i > 0 ? " / " : "") + Flow.Lobby.names[i];
            Debug.Log("[AiDemo] 大廳：電腦商人=" + Flow.AiCount + " 難度=" + Flow.AiLevel
                      + " 名單(" + (Flow.Lobby != null && Flow.Lobby.names != null ? Flow.Lobby.names.Length : -1) + ")=" + names);
            if (!string.IsNullOrEmpty(_shotPath)) yield return Shot("_ai_lobby");

            Flow.StartMatch();
            yield return new WaitForSeconds(0.4f);
            Debug.Log("[AiDemo] 開局：總席次=" + Flow.PlayerCount + " 電腦商人=" + Flow.Bots.Count);
            bool seatCheck = Flow.PlayerCount == 4 && Flow.Bots.Count == 3;
            Debug.Log("[AiDemo] " + (seatCheck ? "PASS" : "FAIL") + " 席次：預期 4 席（1 真人 + 3 電腦）");

            // 讓電腦商人自己跑 60 秒模擬時間（不給玩家任何指令）
            int maxOrders = 0;
            for (int i = 0; i < 300 && Flow.Sim != null && !Flow.Sim.Finished; i++)
            {
                Flow.Update(0.2f);
                if (Flow.Sim.Orders.Count > maxOrders) maxOrders = Flow.Sim.Orders.Count;
            }
            yield return null;
            yield return Shot("_ai_game");

            if (Flow.Sim != null)
            {
                var sim = Flow.Sim;
                string rows = "";
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    var p = sim.Players[i];
                    int myOrders = 0, myItems = 0;
                    for (int k = 0; k < sim.Orders.Count; k++) if (sim.Orders[k].Seller == i) myOrders++;
                    for (int k = 0; k < p.Items.Count; k++) if (p.Items[k].Owner == i && !p.Items[k].InArsenal) myItems++;
                    rows += "\n   席" + i + " " + p.Name + (p.IsBot ? "(電腦)" : "(真人)")
                          + " 現金=" + p.Cash + " 掛單=" + myOrders + " 倉庫=" + myItems
                          + " 鍛造中=" + p.Crafts.Count + " 紅券=" + p.Bonds[0] + " 藍券=" + p.Bonds[1]
                          + " 銷售額=" + p.Volume[0] + "+" + p.Volume[1];
                }
                Debug.Log("[AiDemo] t=" + sim.T.ToString("F0") + "s 訂單簿=" + sim.Orders.Count
                          + "（尖峰 " + maxOrders + "）" + rows);
                int activeBots = 0;
                for (int i = 1; i < sim.Players.Count; i++) if (sim.Players[i].Cash != Profiteer.Sim.Balance.StartingCash) activeBots++;
                Debug.Log("[AiDemo] " + (activeBots >= 2 ? "PASS" : "FAIL")
                          + " 電腦商人在動：3 席裡有 " + activeBots + " 席的現金已偏離開局值（需要 >= 2）");
                Debug.Log("[AiDemo] " + (maxOrders > 0 ? "PASS" : "FAIL") + " 電腦商人會掛單（訂單簿尖峰 " + maxOrders + " 張）");

                // ---- v2.7 任務：四席都拿到 3 張卡，而且對局中獎金必須是 0 ----
                int seatsWithCards = 0;
                int bonusMid = 0;
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    var st = sim.Players[i].Missions;
                    if (st.Cards != null && st.Cards.Length == 3) seatsWithCards++;
                    bonusMid += st.Bonus;
                    string cs = "";
                    for (int k = 0; k < st.Cards.Length; k++)
                    {
                        var c = st.Cards[k];
                        cs += (k > 0 ? " / " : "") + "[段" + c.Tier + " " + c.Id
                              + (c.Target >= 0 ? "→" + c.Target : "") + " " + c.Need
                              + (c.Done ? " 已達成" : "") + "]";
                    }
                    Debug.Log("[AiDemo] 任務 席" + i + " " + sim.Players[i].Name + "：" + cs);
                }
                Debug.Log("[AiDemo] " + (seatsWithCards == sim.Players.Count ? "PASS" : "FAIL")
                          + " 每席都有 3 張任務卡（" + seatsWithCards + "/" + sim.Players.Count + "）");
                Debug.Log("[AiDemo] " + (bonusMid == 0 ? "PASS" : "FAIL")
                          + " 對局中任務獎金合計 = 0（實際 " + bonusMid + "G，獎金只在結算時計入）");
                int leak = 0;
                if (Flow.Pub != null && Flow.Pub.players != null)
                {
                    for (int i = 0; i < Flow.Pub.players.Length; i++)
                    {
                        var pp = Flow.Pub.players[i];
                        if (pp.mId != null && pp.mId.Length > 0) leak++;
                        if (pp.mBonus != 0 || pp.mDone != 0) leak++;
                    }
                }
                Debug.Log("[AiDemo] " + (leak == 0 ? "PASS" : "FAIL")
                          + " 任務是私密資料：公開快照洩漏欄位數 = " + leak);

                // 拍「我的任務」面板（點自己頭像展開的那一張）
                if (Gui != null)
                {
                    Gui.MissionPanelOpen = true;
                    yield return null;
                    yield return Shot("_ai_mission");
                    Gui.MissionPanelOpen = false;
                }
            }

            // 跑到結束，拍結算名次（證明電腦商人真的會被排進名次表）
            for (int i = 0; i < 4000 && Flow.Sim != null && !Flow.Sim.Finished; i++) Flow.Update(0.2f);
            Flow.Update(0.1f);
            yield return new WaitForSeconds(0.6f);
            if (Flow.Sim != null)
            {
                var sim = Flow.Sim;
                string rank = "";
                for (int i = 0; i < sim.FinalRanking.Length; i++)
                {
                    int pid = sim.FinalRanking[i];
                    rank += (i > 0 ? " > " : "") + (pid + 1) + "." + sim.Players[pid].Name
                          + "(" + sim.WealthOf(pid) + "G)";
                }
                Debug.Log("[AiDemo] 結束 t=" + sim.T.ToString("F0") + "s 勝方=" + sim.WinnerFaction + " 名次：" + rank);

                // ---- v2.7 任務結算：每人拿了幾張、多少錢，以及名次是否真的看「總額」 ----
                bool orderOk = true;
                string mrow = "";
                for (int i = 0; i < sim.FinalRanking.Length; i++)
                {
                    int pid = sim.FinalRanking[i];
                    var st = sim.Players[pid].Missions;
                    long trade = sim.TradeWealthOf(pid);
                    long bonus = sim.MissionBonusOf(pid);
                    mrow += "\n   " + (i + 1) + ". " + sim.Players[pid].Name
                          + " 交易=" + trade + " 任務=" + bonus + " 總額=" + (trade + bonus)
                          + " 卡達成=" + st.DoneCount + "/" + st.Cards.Length;
                    if (i > 0)
                    {
                        int prev = sim.FinalRanking[i - 1];
                        if (sim.TotalScoreOf(prev) < sim.TotalScoreOf(pid)) orderOk = false;
                    }
                }
                Debug.Log("[AiDemo] 任務結算：" + mrow);
                Debug.Log("[AiDemo] " + (orderOk ? "PASS" : "FAIL")
                          + " 名次＝交易＋任務（由高到低，沒有倒插）");
            }
            yield return Shot("_ai_result");
            Debug.Log("[AiDemo] 完成");
            yield return new WaitForSeconds(0.4f);
            Application.Quit();
        }

        /// <summary>
        /// 只給驗收用（-aimixdemo）：房主先加滿 3 個電腦商人，**然後**才有真人客人加入。
        /// 要證明的是「混編房間」這條路：房間只有 4 席，客人一進來就該把多餘的電腦商人擠掉，
        /// 名單不能變成 5 個人、開局也不能悄悄少一席（看到的要等於玩到的）。
        /// 搭配 `-autojoin <ip> -joinhold <secs>` 啟動客人端。
        /// </summary>
        private System.Collections.IEnumerator AiMixDemoRoutine()
        {
            yield return new WaitForSeconds(1.2f);
            Flow.StartHost("房主");
            yield return new WaitForSeconds(0.6f);
            Flow.AiLevel = Profiteer.Sim.AiSkill.Normal;
            Flow.SetAiCount(3);
            yield return new WaitForSeconds(1.0f);

            string n0 = LobbyNamesText();
            Debug.Log("[AiMix] 客人加入前：電腦商人=" + Flow.AiCount + " 名單(" + LobbyNameCount() + ")=" + n0);

            // 等真人客人連上（最多 30 秒）
            int waited = 0;
            for (int i = 0; i < 60; i++)
            {
                if (Flow.Server != null && Flow.Server.ClientIds().Count > 0) break;
                waited += 500;
                yield return new WaitForSeconds(0.5f);
            }
            bool guestIn = Flow.Server != null && Flow.Server.ClientIds().Count > 0;
            Debug.Log("[AiMix] " + (guestIn ? "PASS" : "FAIL") + " 客人已連上（等待 " + waited + " ms）");
            yield return new WaitForSeconds(1.2f);   // 等 RebuildLobby 那一輪把多餘的電腦商人擠掉

            int countAfter = LobbyNameCount();
            Debug.Log("[AiMix] 客人加入後：電腦商人=" + Flow.AiCount + " 名單(" + countAfter + ")=" + LobbyNamesText());
            Debug.Log("[AiMix] " + (countAfter <= NetServer.MaxPlayers ? "PASS" : "FAIL")
                      + " 名單沒有超過 4 席（實際 " + countAfter + " 席）");
            if (!string.IsNullOrEmpty(_shotPath)) yield return Shot("_mix_lobby");

            Flow.StartMatch();
            yield return new WaitForSeconds(0.4f);
            int seats = Flow.PlayerCount, bots = Flow.Bots.Count;
            Debug.Log("[AiMix] 開局：總席次=" + seats + " 電腦商人=" + bots);
            Debug.Log("[AiMix] " + (seats == 4 && bots == 2 ? "PASS" : "FAIL")
                      + " 混編席次：預期 4 席（2 真人 + 2 電腦）");

            for (int i = 0; i < 400 && Flow.Sim != null && !Flow.Sim.Finished; i++) Flow.Update(0.2f);
            yield return null;
            if (!string.IsNullOrEmpty(_shotPath)) yield return Shot("_mix_game");

            if (Flow.Sim != null)
            {
                var sim = Flow.Sim;
                string rows = "";
                int moved = 0;
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    var p = sim.Players[i];
                    int myOrders = 0;
                    for (int k = 0; k < sim.Orders.Count; k++) if (sim.Orders[k].Seller == i) myOrders++;
                    if (p.IsBot && p.Cash != Profiteer.Sim.Balance.StartingCash) moved++;
                    rows += "\n   席" + i + " " + p.Name + (p.IsBot ? "(電腦)" : "(真人)")
                          + " 現金=" + p.Cash + " 掛單=" + myOrders + " 鍛造中=" + p.Crafts.Count;
                }
                Debug.Log("[AiMix] t=" + sim.T.ToString("F0") + "s 訂單簿=" + sim.Orders.Count + rows);
                Debug.Log("[AiMix] " + (moved >= 1 ? "PASS" : "FAIL")
                          + " 混編局裡的電腦商人仍在交易（" + moved + "/" + bots + " 席現金已變動）");
            }
            Debug.Log("[AiMix] 完成");
            yield return new WaitForSeconds(0.4f);
            Application.Quit();
        }

        /// <summary>只給驗收用（-autojoin ip -joinhold secs）：加入房間後停著不動，等房主開局再看結果。</summary>
        private System.Collections.IEnumerator JoinHoldRoutine(string ip, int holdSecs)
        {
            yield return new WaitForSeconds(0.5f);
            Flow.Connect(ip, "客人");
            Debug.Log("[JoinHold] 嘗試加入 " + ip);
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSeconds(1.0f);
                Debug.Log("[JoinHold] t=" + (i + 1) + "s state=" + Flow.State + " 名單(" + LobbyNameCount() + ")=" + LobbyNamesText());
            }
            if (!string.IsNullOrEmpty(_shotPath)) yield return Shot("_mix_guest");

            // 等房主按下開始戰爭（最多 holdSecs 秒）
            bool playing = false;
            for (int i = 0; i < Mathf.Max(20, holdSecs * 2); i++)
            {
                if (Flow.State == Profiteer.Net.GameFlow.St.Playing) { playing = true; break; }
                yield return new WaitForSeconds(0.5f);
            }
            Debug.Log("[JoinHold] " + (playing ? "PASS" : "FAIL") + " 客人收到開局通知（state=" + Flow.State + "）");
            yield return new WaitForSeconds(4f);
            Debug.Log("[JoinHold] 結束：state=" + Flow.State + " myId=" + Flow.MyId +
                      " 有快照=" + (Flow.Pub != null) + " 有私密=" + (Flow.Priv != null) +
                      " 對局時間=" + (Flow.Pub != null ? Flow.Pub.t.ToString("F0") : "?") +
                      " 現金=" + (Flow.Priv != null ? Flow.Priv.cash : -1));
            Application.Quit();
        }

        private int LobbyNameCount()
        {
            return (Flow.Lobby != null && Flow.Lobby.names != null) ? Flow.Lobby.names.Length : -1;
        }

        private string LobbyNamesText()
        {
            if (Flow.Lobby == null || Flow.Lobby.names == null) return "(無名單)";
            string s = "";
            for (int i = 0; i < Flow.Lobby.names.Length; i++) s += (i > 0 ? " / " : "") + Flow.Lobby.names[i];
            return s;
        }

        private System.Collections.IEnumerator AutoJoinRoutine(string ip)
        {
            yield return new WaitForSeconds(0.5f);
            Flow.Connect(ip, "客人");
            Debug.Log("[Test] 嘗試加入 " + ip);
            yield return new WaitForSeconds(10f);
            Debug.Log("[Test] 客人狀態：state=" + Flow.State + " myId=" + Flow.MyId +
                      " 有快照=" + (Flow.Pub != null) + " 有私密=" + (Flow.Priv != null) +
                      " 現金=" + (Flow.Priv != null ? Flow.Priv.cash : -1));
            if (Flow.Priv != null) Flow.SendCommand(new Profiteer.Net.CommandDto { cmd = "buy_mat", i1 = 0, i2 = 1 });
            yield return new WaitForSeconds(4f);
            Debug.Log("[Test] 客人下單後現金=" + (Flow.Priv != null ? Flow.Priv.cash : -1) +
                      " 對局時間=" + (Flow.Pub != null ? Flow.Pub.t.ToString("F1") : "?"));
            Application.Quit();
        }

        private System.Collections.IEnumerator DemoRoutine()
        {
            yield return new WaitForSeconds(1.5f);
            yield return Shot("_lobby");

            Flow.StartHost("測試商人");
            yield return new WaitForSeconds(0.8f);
            Flow.StartMatch();
            yield return new WaitForSeconds(0.4f);

            DemoCmd("buy_mat", 0, 5);
            yield return new WaitForSeconds(0.3f);
            DemoCmd("craft", 0, 0);
            yield return new WaitForSeconds(3.2f);
            DemoCmd("buy_mat", 0, 5);
            DemoCmd("buy_mat", 1, 5);
            yield return new WaitForSeconds(0.3f);
            DemoCmd("craft", 1, 0);
            yield return new WaitForSeconds(3.8f);
            DemoCmd("craft", 0, 0);
            yield return new WaitForSeconds(2.0f);
            DemoListEverything();
            yield return new WaitForSeconds(4.0f);
            Gui.Tab = 0; yield return Shot("_materials");
            yield return new WaitForSeconds(0.6f);
            Gui.Tab = 1; yield return Shot("_workshop");
            yield return new WaitForSeconds(0.6f);
            Gui.Tab = 2; yield return Shot("_sales");
            yield return new WaitForSeconds(0.6f);
            Gui.Tab = 3; yield return Shot("_bonds");
            yield return new WaitForSeconds(0.6f);
            // 注意：ScreenCapture 拍的是「本幀結束時」的畫面，所以每一次改狀態都要隔一幀再拍，
            // 否則檔名會跟內容錯開一格（曾發生 _help 拍到選單、_menu 拍到工坊）。
            Gui.HelpOpen = true;
            yield return new WaitForSeconds(0.5f);
            yield return Shot("_help");
            yield return new WaitForSeconds(0.5f);
            Gui.HelpOpen = false;
            Gui.MenuOpen = true;
            yield return new WaitForSeconds(0.5f);
            yield return Shot("_menu");
            yield return new WaitForSeconds(0.5f);
            Gui.MenuOpen = false;
            Gui.Tab = 1;
            yield return new WaitForSeconds(0.8f);
            yield return Shot("_game");

            // 跑到「暗標急單」出現，截一張驗證急單自成一列的新版面
            bool gotSealed = false;
            if (Flow.Sim != null)
            {
                for (int i = 0; i < 900 && !Flow.Sim.Finished && !gotSealed; i++)
                {
                    Flow.Update(0.2f);
                    DemoListEverything();
                    if (i % 20 == 0) { DemoCmd("buy_mat", 0, 5); DemoCmd("craft", 0, 0); }
                    if (Flow.Sim.Bid != null && Flow.Sim.Bid.Active) gotSealed = true;
                }
            }
            if (gotSealed)
            {
                Gui.Tab = 2;
                yield return new WaitForSeconds(0.8f);
                yield return Shot("_sealed");
                Gui.Tab = 3;
                yield return new WaitForSeconds(0.8f);
                yield return Shot("_sealed_bond");
                Gui.Tab = 1;
                yield return new WaitForSeconds(0.8f);
                yield return Shot("_sealed_shop");
            }

            // v2.5：戰爭市場（第 5 個頁籤）。示範局一路把貨掛給紅國，紅國會很快打贏，
            // 所以這一段必須排在「對局結束」之前，而且要卡在獨家供應權開拍（T≈90）的窗口內截圖。
            if (Flow.Sim != null && !Flow.Sim.Finished)
            {
                bool funded = false, wsabbed = false, aucOpen = false;
                for (int i = 0; i < 900 && !Flow.Sim.Finished; i++)
                {
                    Flow.Update(0.2f);
                    DemoListEverything();
                    if (i % 10 == 0) { DemoCmd("buy_mat", 0, 5); DemoCmd("craft", 0, 0); }
                    var me = Flow.Sim.P(0);
                    if (!funded && me.Cash >= Balance.FundCostMorale) { DemoCmd("fund", 0, 0); funded = true; }
                    if (funded && !wsabbed && me.Cash >= Balance.WSabCostRaidArsenal) { DemoCmd("wsab", 1, 1); wsabbed = true; }
                    if (Flow.Sim.AuctionOf(Faction.Red) != null) { aucOpen = true; break; }
                }
                Debug.Log("[Demo] 戰爭市場：注資=" + funded + " 破壞=" + wsabbed + " 拍賣中=" + aucOpen
                          + " t=" + Flow.Sim.T.ToString("F0"));
                Gui.Tab = 4;
                yield return new WaitForSeconds(0.8f);
                yield return new WaitForSeconds(0.8f);
                yield return Shot("_war");
                Gui._warPage = true;                 // 破壞頁
                Gui.WarSide = 1;
                yield return new WaitForSeconds(0.8f);
                yield return Shot("_war_wsab");
                Gui._warPage = false;
                Gui.WarSide = 0;
            }

            // v2.4：跑到「兩國急需不同武器」的局面，截圖驗證急需徽章 / 工坊標籤 / 賣單 ★
            if (Flow.Sim != null)
            {
                bool distinct = false;
                for (int i = 0; i < 1500 && !Flow.Sim.Finished; i++)
                {
                    Flow.Update(0.2f);
                    DemoListEverything();
                    if (i % 10 == 0) { DemoCmd("buy_mat", 0, 5); DemoCmd("buy_mat", 1, 5); DemoCmd("craft", 0, 0); }
                    if (i % 40 == 0) DemoCmd("craft", 1, 0);
                    if (Flow.Sim.UrgentBp[0] != Flow.Sim.UrgentBp[1] && Flow.Sim.T > 200) { distinct = true; break; }
                }
                Debug.Log("[Demo] 急需狀態：紅 " + Flow.Sim.UrgentBp[0] + "(" + Flow.Sim.UrgentTag[0] + ") / 藍 "
                          + Flow.Sim.UrgentBp[1] + "(" + Flow.Sim.UrgentTag[1] + ") 不同=" + distinct + " t=" + Flow.Sim.T.ToString("F0"));
                Gui.Tab = 1;
                yield return new WaitForSeconds(0.8f);
                yield return new WaitForSeconds(0.8f);   // ScreenCapture 拍的是本幀結束時的畫面，多等一幀才不會錯位
                yield return Shot("_urgent_shop");
                Gui.Tab = 2;
                yield return new WaitForSeconds(0.8f);
                yield return new WaitForSeconds(0.8f);
                yield return Shot("_urgent_sales");
                // 模擬「點急需徽章」：跳工坊 ＋ 對應列閃 1.5 秒
                Gui.Tab = 1;
                Gui.HighlightBlueprint(Flow.Sim.UrgentBp[0]);
                yield return new WaitForSeconds(0.4f);
                yield return new WaitForSeconds(0.4f);
                yield return Shot("_urgent_highlight");
            }

            // 快速跑到結束，驗證結算畫面
            // 過程中反覆買 1 張紅國債券：示範局把所有貨都掛給紅國，紅國幾乎必勝，這樣結算畫面
            // 才會出現「（債券×1）」那一段；不買的話債券永遠是 0，截圖驗不到新格式。
            // 不能只在開頭買一次 —— 開局現金 800、賣貨之後才有錢，買失敗會直接跳過。
            if (Flow.Sim != null)
            {
                for (int i = 0; i < 4000 && !Flow.Sim.Finished; i++)
                {
                    Flow.Update(0.2f);
                    DemoListEverything();
                    if (i % 20 == 0) { DemoCmd("buy_mat", 0, 5); DemoCmd("craft", 0, 0); }
                    if (i % 40 == 0) DemoCmd("bond_buy", 0, 1);
                }
                var me0 = Flow.Sim.P(0);
                Debug.Log("[Demo] 結算前：現金=" + me0.Cash + " 紅券=" + me0.Bonds[0] + " 藍券=" + me0.Bonds[1]
                          + " 勝方=" + Flow.Sim.WinnerFaction + " 時間=" + Flow.Sim.T.ToString("F0"));
            }
            Flow.Update(0.1f);
            yield return new WaitForSeconds(1.2f);
            yield return Shot("_result");
            Debug.Log("[Demo] 完成，結束時間 " + (Flow.Pub != null ? Flow.Pub.t.ToString("F0") : "?") + "s，勝方 " + (Flow.Pub != null ? Flow.Pub.winner.ToString() : "?"));
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        private void OnApplicationQuit()
        {
            if (Flow != null) Flow.Shutdown();
        }
    }
}
