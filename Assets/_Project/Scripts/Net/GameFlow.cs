// 遊戲流程：大廳 → 對局 → 結算。房主跑權威模擬，客機只送指令與收快照。
using System;
using System.Collections.Generic;
using Profiteer.Sim;
using UnityEngine;

namespace Profiteer.Net
{
    public struct FxEvent
    {
        public string kind;
        public int a, b, c;
        public float time;
    }

    public class GameFlow
    {
        public enum St { Lobby, Playing, Result }

        public St State = St.Lobby;
        public bool IsHost;
        public string MyName = "商人";
        public int MyId;
        public string JoinIp = "127.0.0.1";
        public string Status = "";

        public NetServer Server;
        public NetClient Client;
        public MatchSim Sim;

        public SimSnapshotDto Pub;
        public PrivDto Priv;
        public LobbyDto Lobby;

        /// <summary>只給 -lobbydemo 截圖驗證用：非 null 時房間名單改用這份假資料。正常遊玩永遠是 null。</summary>
        public string[] DebugLobbyNames;

        // ---- 電腦商人（AI 商人）----
        // 房主可以在大廳加 0–3 個電腦商人補位（一局最多 4 席，含真人）。
        // 它們由 DealerAi 驅動，走的是和真人完全相同的 sim.DoXxx 指令路徑。
        public const int MaxAi = 3;
        public int AiCount;
        public AiSkill AiLevel = AiSkill.Normal;
        public readonly List<DealerAi> Bots = new List<DealerAi>();

        /// <summary>電腦商人的名字（固定三個，讓家人一眼看得出哪幾席不是人）。</summary>
        public static readonly string[] AiSeatNames = { "禿鷹", "眼鏡蛇", "老狐狸" };

        public static string AiName(int i)
        {
            string n = AiSeatNames[i < 0 || i >= AiSeatNames.Length ? 0 : i];
            return Loc.Get("ai_tag") + "·" + n;
        }

        /// <summary>房間還剩幾個空位（真人 + 電腦一起算，上限 NetServer.MaxPlayers）。</summary>
        public int FreeSeats
        {
            get
            {
                int clients = (Server != null) ? Server.ClientIds().Count : 0;
                return Math.Max(0, NetServer.MaxPlayers - 1 - clients - AiCount);
            }
        }

        /// <summary>設定電腦商人數（會被房間空位夾住，最多 3 個）。</summary>
        public void SetAiCount(int n)
        {
            int clients = (Server != null) ? Server.ClientIds().Count : 0;
            int room = Math.Max(0, NetServer.MaxPlayers - 1 - clients);
            int max = Math.Min(MaxAi, room);
            if (n < 0) n = 0;
            if (n > max) n = max;
            AiCount = n;
            RebuildLobby();
        }

        /// <summary>切換電腦商人的難度（新手 → 一般 → 困難 → 冠軍）。</summary>
        public void CycleAiLevel(int dir)
        {
            int n = (int)AiLevel + (dir >= 0 ? 1 : -1);
            int m = 4;
            n = ((n % m) + m) % m;
            AiLevel = (AiSkill)n;
            RebuildLobby();
        }

        public readonly List<FxEvent> Fx = new List<FxEvent>();
        public float SprintNoticeAt = -99f;

        private readonly List<SimEvent> _netEvents = new List<SimEvent>();
        private float _netAcc;
        private float _lobbyAcc;
        private readonly Dictionary<int, int> _clientToPlayer = new Dictionary<int, int>();
        private readonly List<int> _playerClient = new List<int>();

        public int PlayerCount { get { return Sim != null ? Sim.Players.Count : 0; } }

        // ====================================================================
        //  大廳
        // ====================================================================
        public bool StartHost(string name)
        {
            MyName = name;
            MyId = 0;
            IsHost = true;
            Server = new NetServer();
            if (!Server.Start(NetServer.DefaultPort))
            {
                Status = Loc.Get("connect_failed");
                Server = null;
                IsHost = false;
                return false;
            }
            State = St.Lobby;
            RebuildLobby();
            return true;
        }

        public void Connect(string ipPort, string name)
        {
            string ip = (ipPort ?? "").Trim();
            int port = NetServer.DefaultPort;
            int colon = ip.LastIndexOf(':');
            if (colon > 0)
            {
                int p;
                if (int.TryParse(ip.Substring(colon + 1), out p) && p > 0) port = p;
                ip = ip.Substring(0, colon);
            }
            if (ip.Length == 0) ip = "127.0.0.1";
            MyName = name;
            JoinIp = ip;
            IsHost = false;
            Status = Loc.Get("connecting");
            Client = new NetClient();
            Client.ConnectAsync(ip, port, name);
            State = St.Lobby;
        }

        public int HostPort { get { return Server != null ? Server.Port : NetServer.DefaultPort; } }

        private void RebuildLobby()
        {
            var names = new List<string>();
            var ids = new List<int>();
            names.Add(MyName);
            ids.Add(0);
            if (Server != null)
            {
                var clients = Server.ClientIds();
                for (int i = 0; i < clients.Count; i++)
                {
                    names.Add(Server.ClientName(clients[i]));
                    ids.Add(clients[i]);
                }
            }

            // 真人優先：客人中途加入把房間坐滿時，把多餘的電腦商人擠掉。
            // 不擠的話名單會出現 5 個人（超過一局的 4 席），開局時又悄悄少一個 —— 看到的和玩到的不一致。
            int humans = names.Count;
            int cap = Math.Max(0, Math.Min(MaxAi, NetServer.MaxPlayers - humans));
            if (AiCount > cap) AiCount = cap;

            var dto = new LobbyDto { started = false, ids = ids.ToArray(), names = names.ToArray() };

            // 電腦商人排在真人後面（id 從 100 起，不會和真人的連線 id 撞號）。
            // 它們不是真的連線，只是房間名單上的席位。
            if (AiCount > 0)
            {
                for (int i = 0; i < AiCount && i < AiSeatNames.Length; i++)
                {
                    names.Add(AiName(i));
                    ids.Add(100 + i);
                }
                dto.ids = ids.ToArray();
                dto.names = names.ToArray();
            }

            // 只給「多人房間」截圖驗證用（-lobbydemo）：假造一份名單，證明 4 人時
            // 「開始戰爭」按鈕還在畫面內。正常遊玩這個欄位永遠是 null。
            if (DebugLobbyNames != null)
            {
                var fn = new List<string>(DebugLobbyNames);
                var fi = new List<int>();
                for (int i = 0; i < fn.Count; i++) fi.Add(100 + i);
                dto.ids = fi.ToArray();
                dto.names = fn.ToArray();
            }

            Lobby = dto;
            if (Server != null) Server.Broadcast("lobby", Json.To(dto));
        }

        public void StartMatch()
        {
            if (!IsHost || Server == null) return;
            var clients = Server.ClientIds();
            int humans = 1 + clients.Count;
            // 電腦商人補位；房間上限 NetServer.MaxPlayers
            int bots = Math.Min(AiCount, Math.Max(0, NetServer.MaxPlayers - humans));
            int n = humans + bots;
            _clientToPlayer.Clear();
            _playerClient.Clear();
            Bots.Clear();
            _playerClient.Add(-1); // 房主自己
            Sim = new MatchSim(n, Environment.TickCount & 0x7fffffff);
            Sim.Players[0].Name = MyName;
            for (int i = 0; i < clients.Count; i++)
            {
                int pidx = i + 1;
                _clientToPlayer[clients[i]] = pidx;
                _playerClient.Add(clients[i]);
                Sim.Players[pidx].Name = Server.ClientName(clients[i]);
            }
            // 電腦商人：佔用最後幾席。_playerClient 填 -1 → Publish() 不會對它送私密快照。
            for (int i = 0; i < bots; i++)
            {
                int pidx = humans + i;
                _playerClient.Add(-1);
                Sim.Players[pidx].Name = AiName(i);
                Sim.Players[pidx].IsBot = true;
                Bots.Add(new DealerAi(pidx, AiLevel) { Name = Sim.Players[pidx].Name });
            }
            State = St.Playing;
            MyId = 0;
            _netAcc = 0;
            Fx.Clear();

            // v2.7 隱藏個人任務：席位（含哪些是電腦商人）都確定之後才抽卡，
            // 這樣「指定對手」型的卡才不會抽到一個其實是電腦的席位。
            Sim.AssignMissions();

            var startedDto = new LobbyDto { started = true, ids = new int[0], names = new string[0] };
            Server.Broadcast("lobby", Json.To(startedDto));
            for (int i = 0; i < clients.Count; i++)
                Server.Send(clients[i], "start", _clientToPlayer[clients[i]].ToString());

            Debug.Log("[Net] 對局開始：真人 " + humans + " 席、電腦商人 " + bots + " 席（難度 " + AiLevel + "）");
            Publish();
        }

        public void BackToLobby()
        {
            State = St.Lobby;
            Sim = null;
            Pub = null;
            Priv = null;
            Fx.Clear();
            Bots.Clear();
            if (IsHost && Server != null) RebuildLobby();
        }

        // ====================================================================
        //  更新
        // ====================================================================
        public void Update(float dt)
        {
            if (IsHost) UpdateHost(dt);
            else UpdateClient(dt);
        }

        private void UpdateHost(float dt)
        {
            NetServer.Inbound m;
            while (Server != null && Server.TryDequeue(out m)) HandleInbound(m);

            if (State == St.Playing && Sim != null)
            {
                // 電腦商人先決策、再推進模擬 —— 和真人的指令（在 HandleInbound 就送進 sim）
                // 在同一個 tick 生效，不會有人偷跑一幀。
                for (int i = 0; i < Bots.Count; i++)
                {
                    try { Bots[i].Tick(Sim); }
                    catch (Exception ex) { Debug.LogWarning("[AI] 電腦商人 " + Bots[i].Name + " 例外：" + ex.Message); }
                }
                Sim.Update(dt);
                var evs = Sim.DrainEvents();
                for (int i = 0; i < evs.Count; i++)
                {
                    _netEvents.Add(evs[i]);
                    HandleLocalEvent(evs[i]);
                }

                _netAcc += dt;
                if (_netAcc >= 0.1f) { _netAcc = 0; Publish(); }

                if (Sim.Finished) { State = St.Result; Publish(); }
            }
            else if (State == St.Lobby && Server != null)
            {
                _lobbyAcc += dt;
                if (_lobbyAcc > 0.5f) { _lobbyAcc = 0; RebuildLobby(); }
            }
        }

        private void UpdateClient(float dt)
        {
            if (Client == null) return;
            if (Client.Failed && State == St.Lobby) { Status = Loc.Get("connect_failed"); }
            NetMsg msg;
            while (Client.TryRead(out msg))
            {
                switch (msg.t)
                {
                    case "lobby":
                        Lobby = Json.From<LobbyDto>(msg.body);
                        if (Lobby != null && !Lobby.started && State == St.Result)
                        {
                            State = St.Lobby;
                            Pub = null;
                            Priv = null;
                            Fx.Clear();
                            Status = "";
                        }
                        break;
                    case "start":
                        int idx;
                        if (int.TryParse(msg.body, out idx)) MyId = idx;
                        Debug.Log("[Net] 對局開始，我的玩家編號 = " + MyId);
                        State = St.Playing;
                        Fx.Clear();
                        Status = "";
                        break;
                    case "pub":
                        var p = Json.From<SimSnapshotDto>(msg.body);
                        if (p != null) { Pub = p; IngestClientEvents(p); }
                        break;
                    case "priv":
                        var q = Json.From<PrivDto>(msg.body);
                        if (q != null) Priv = q;
                        break;
                    case "toast":
                        Ui.Toast(msg.body);
                        break;
                }
            }
            if (State == St.Playing && Pub != null && Pub.finished) State = St.Result;
            if (State == St.Result && Client != null && !Client.Connected) Status = Loc.Get("disconnected");
        }

        private void IngestClientEvents(SimSnapshotDto p)
        {
            if (p.events == null) return;
            for (int i = 0; i < p.events.Length; i++)
            {
                var parts = p.events[i].Split('|');
                if (parts.Length < 4) continue;
                int a, b, c;
                int.TryParse(parts[1], out a);
                int.TryParse(parts[2], out b);
                int.TryParse(parts[3], out c);
                var e = new FxEvent { kind = parts[0], a = a, b = b, c = c, time = Time.unscaledTime };
                Fx.Add(e);
                HandleLocalEvent(new SimEvent(parts[0], a, b, c));
            }
        }

        /// <summary>只處理「與自己有關」的提示與音效。</summary>
        private void HandleLocalEvent(SimEvent e)
        {
            switch (e.Kind)
            {
                case "sale":
                    if (e.A == MyId) { SfxBank.Play("sfx_coins"); Ui.Toast(Loc.F("sold_one", Loc.Faction(e.B), Ui.Money(e.C))); }
                    break;
                case "craft":
                    SfxBank.Play("sfx_craft");
                    break;
                case "backfire":
                    SfxBank.Play("sfx_backfire");
                    break;
                case "exposed":
                    if (e.A == MyId) { Ui.Toast(Loc.F("exposed", Loc.Faction(e.B))); SfxBank.Play("sfx_error"); }
                    break;
                case "phase":
                    SfxBank.Play("sfx_phase");
                    break;
                case "sprint":
                    SfxBank.Play("sfx_bid");
                    SprintNoticeAt = Time.unscaledTime;
                    break;
                case "urgent":
                    // v2.4：某國當期急需換單（紅急 / 藍急）
                    SfxBank.Play("sfx_click");
                    Ui.Toast(Loc.F("urgent_toast", Loc.Faction(e.A), Loc.Blueprint(e.B), Loc.UrgentTag(e.C)));
                    break;
                case "sealed_open":
                    SfxBank.Play("sfx_bid");
                    break;
                case "sealed_win":
                    if (e.A == MyId) { SfxBank.Play("sfx_coins"); Ui.Toast(Loc.F("sealed_bid") + " ✓ +" + Ui.Money(e.B) + "G"); }
                    break;
                case "inspector_hit":
                    if (e.A == MyId) Ui.Toast(Loc.Get("inspector_hit"));
                    if (e.B == MyId) Ui.Toast(Loc.Get("inspector_hit"));
                    break;
                case "inspector_miss":
                    if (e.A == MyId) Ui.Toast(Loc.F("inspector_miss", Balance.InspectorWrongFine));
                    break;
                case "relief":
                    if (e.A == MyId) Ui.Toast(Loc.F("relief", Balance.ReliefCash));
                    break;
                case "finish":
                    SfxBank.Play("sfx_win");
                    break;
                case "siege":
                    SfxBank.Play("sfx_cannon");
                    break;
                // ---- v2.5 戰爭市場 ----
                // 注資與破壞是「匿名公開」：全場都聽到號角／爆炸，但沒有人知道是誰做的。
                case "fund":
                    SfxBank.Play("sfx_horn");
                    Ui.Toast(Loc.F("fund_toast", Loc.Faction(e.A), Loc.FundItem(e.B)));
                    break;
                case "wsab":
                    SfxBank.Play("sfx_boom");
                    Ui.Toast(Loc.F("wsab_toast", Loc.Faction(e.A), Loc.WSabItem(e.B)));
                    break;
                case "excl_open":
                    SfxBank.Play("sfx_bid");
                    Ui.Toast(Loc.F("excl_open_toast", Balance.ExclBasePrice));
                    break;
                case "excl_win":
                    SfxBank.Play("sfx_coins");
                    Ui.Toast(Loc.F("excl_win_toast", Loc.Faction(e.A), e.B, Ui.Money(e.C)));
                    break;
                case "excl_void":
                    Ui.Toast(Loc.F("excl_void_toast", Loc.Faction(e.A)));
                    break;
                case "excl_expire":
                    Ui.Toast(Loc.F("excl_expired", Loc.Faction(e.A)));
                    break;
            }
            Fx.Add(new FxEvent { kind = e.Kind, a = e.A, b = e.B, c = e.C, time = Time.unscaledTime });
        }

        private void Publish()
        {
            if (Sim == null) return;
            Pub = SimView.BuildPublic(Sim, _netEvents);
            _netEvents.Clear();
            Priv = SimView.BuildPrivate(Sim, MyId);
            if (Server != null)
            {
                Server.Broadcast("pub", Json.To(Pub));
                for (int i = 1; i < _playerClient.Count; i++)
                {
                    int cid = _playerClient[i];
                    if (cid < 0) continue;
                    if (Sim.PlayerCount <= i) continue;
                    Server.Send(cid, "priv", Json.To(SimView.BuildPrivate(Sim, i)));
                }
            }
        }

        // ====================================================================
        //  指令
        // ====================================================================
        private void HandleInbound(NetServer.Inbound m)
        {
            switch (m.type)
            {
                case "__connected":
                    Debug.Log("[Net] 有人連進來了 id=" + m.id);
                    RebuildLobby();
                    break;
                case "__disconnected":
                    {
                        int pidx;
                        if (_clientToPlayer.TryGetValue(m.id, out pidx) && Sim != null && !Sim.Finished)
                            Sim.SetOnline(pidx, false);
                        RebuildLobby();
                        break;
                    }
                case "hello":
                    if (Server != null) Server.SetName(m.id, m.body);
                    RebuildLobby();
                    Server.Send(m.id, "welcome", m.id.ToString());
                    Debug.Log("[Net] 客人 " + m.body + " 已加入（id=" + m.id + "）");
                    break;
                case "cmd":
                    {
                        if (State != St.Playing) return;
                        int pidx;
                        if (!_clientToPlayer.TryGetValue(m.id, out pidx)) return;
                        var cmd = Json.From<CommandDto>(m.body);
                        if (cmd != null) Apply(pidx, cmd);
                        break;
                    }
            }
        }

        public void SendCommand(CommandDto c)
        {
            if (IsHost) Apply(MyId, c);
            else if (Client != null) Client.Send("cmd", Json.To(c));
        }

        private void Apply(int playerIndex, CommandDto c)
        {
            if (Sim == null || Sim.Finished) return;
            string err = null;
            switch (c.cmd)
            {
                case "buy_mat": err = Sim.DoBuyMaterial(playerIndex, (Mat)c.i1, c.i2, c.i3 == 1); break;
                case "craft": err = Sim.DoStartCraft(playerIndex, c.i1, c.b1); break;
                case "list": err = Sim.DoListOrder(playerIndex, c.i1, (Faction)c.i2, c.i3); break;
                case "cancel": err = Sim.DoCancelOrder(playerIndex, c.i1); break;
                case "bond_buy": err = Sim.DoBuyBond(playerIndex, (Faction)c.i1, c.i2); break;
                case "bond_sell": err = Sim.DoSellBond(playerIndex, (Faction)c.i1, c.i2); break;
                case "sabotage": err = Sim.DoSabotage(playerIndex, c.i1, c.i2, (Faction)c.i3); break;
                case "bid": err = Sim.DoSubmitSealedBid(playerIndex, c.i1, c.arr, c.i2); break;
                // v2.5 戰爭市場
                case "fund": err = Sim.DoFundWar(playerIndex, (Faction)c.i1, c.i2); break;
                case "wsab": err = Sim.DoWarSabotage(playerIndex, c.i1, (Faction)c.i2); break;
                case "exbid": err = Sim.DoBidExclusive(playerIndex, (Faction)c.i1, c.i2); break;
                case "surrender": Sim.DoSurrender(playerIndex); break;
            }
            if (!string.IsNullOrEmpty(err) && playerIndex == (IsHost ? 0 : MyId))
            {
                Ui.Toast(ErrText(err));
                SfxBank.Play("sfx_error");
            }
        }

        public static string ErrText(string code)
        {
            switch (code)
            {
                case "not enough cash": return Loc.Get("not_enough_cash");
                case "not enough material": return Loc.Get("not_enough_mat");
                case "no free slot": return Loc.Get("no_free_slot");
                case "sold out": return Loc.Get("sold_out");
                case "match over": return Loc.Get("match_over");
                case "cap reached": return Loc.Get("bond_locked");
                case "not enough bonds": return Loc.Get("bond_locked");
                case "cooldown": return Loc.Get("skill_cd");
                case "shielded": return Loc.Get("shielded");
                case "too many orders": return Loc.Get("too_many_orders");
                case "blacklisted": return Loc.Get("blacklisted");
                case "locked": return Loc.Get("locked_phase");
                // v2.5 戰爭市場
                case "too late": return Loc.Get("war_too_late");
                case "exclusive": return Loc.Get("excl_locked");
                case "no auction": return Loc.Get("excl_no_auction");
                case "too low": return Loc.Get("excl_too_low");
                case "already bid": return Loc.Get("excl_already");
                case "no arsenal": return Loc.Get("wsab_no_arsenal");
                case "disabled": return Loc.Get("war_off");
                default: return code;
            }
        }

        public void Shutdown()
        {
            if (Server != null) { Server.Stop(); Server = null; }
            if (Client != null) { Client.Stop(); Client = null; }
            Bots.Clear();
            Sim = null;
            State = St.Lobby;
        }
    }
}
