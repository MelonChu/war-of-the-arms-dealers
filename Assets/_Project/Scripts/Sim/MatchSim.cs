// ============================================================================
//  MatchSim — 伺服器權威的完整對局模擬（純 C#，無 UnityEngine 依賴）
//  對應設計文件 §4.1–4.10
// ============================================================================
using System;
using System.Collections.Generic;

namespace Profiteer.Sim
{
    public class MatchSim
    {
        // ---- 對局狀態 ----
        public List<PlayerState> Players = new List<PlayerState>();
        public List<Order> Orders = new List<Order>();
        public List<SimEvent> Events = new List<SimEvent>();

        public double T;
        public bool Running = true;
        public bool Finished;
        public int WinnerFaction = -1;

        public double[] Hp = { Balance.BaseHp, Balance.BaseHp };
        public double[] HpMax = { Balance.BaseHp, Balance.BaseHp };
        public double Z = Balance.FrontlineStart;
        public int[] Outposts = { 0, 0, 0 };              // 0 中立 / 1 紅 / 2 藍
        public Phase CurPhase = Phase.Cold;

        public int[] MatStock = new int[3];
        public int[] MatMax = new int[3];

        public List<Item>[] Arsenal = { new List<Item>(), new List<Item>() };
        public double[] AiBudget = { 0, 0 };
        public double[] RumorUntil = { -1, -1 };

        // ---- v2.4 當期急需（§3）----
        public int[] UrgentBp = { -1, -1 };          // 該國當期急需 BlueprintId
        public int[] UrgentTag = { 0, 0 };           // UrgentReasonTag
        public double[] UrgentTimer = { Balance.UrgentRefreshInterval, Balance.UrgentRefreshInterval };
        private readonly int[][] _recentEquip = { new int[Balance.UrgentRecentWindow], new int[Balance.UrgentRecentWindow] };
        private readonly int[] _recentHead = { 0, 0 };
        private readonly int[] _recentCount = { 0, 0 };
        private readonly bool[] _crisisSeen = { false, false };
        private readonly bool[] _breachSeen = { false, false };
        private bool _urgentForceRefresh;

        public SealedBid Bid = new SealedBid();
        public List<SealedBidEntry> BidEntries = new List<SealedBidEntry>();
        public string[] LastBidResult = new string[0];
        public int[] FinalRanking = new int[0];

        // ---- v2.5 戰爭市場（規格 v2.5_WarMarket.md §7.1）----
        // 6 格索引 = (faction 0/1) * 3 + item(0..2)
        public double[] FundLeft = new double[6];      // 絕對到期時間（T 相比）
        public int[] FundStack = new int[6];           // 連注次數 0..3
        public double[] FundDecayAt = new double[6];   // 連注次數何時歸零
        public double[] WSabLeft = new double[6];      // 破壞剩餘（絕對到期時間）
        public double[] ExclLeft = { 0, 0 };           // 該國獨家權剩餘（絕對到期時間）
        public int[] ExclOwner = { -1, -1 };           // 該國獨家權得標者
        public List<ExclAuction> ExclAuctions = new List<ExclAuction>();
        public List<ExclEntry> ExclEntries = new List<ExclEntry>();
        public string[] LastExclResult = new string[0];

        public int PlayerCount;

        /// <summary>v2.4：上一波兩國的推進戰力 / 攻城戰力（診斷與離線驗證用，UI 不依賴）。</summary>
        public double[] LastWavePower = { 0, 0 };
        public double[] LastSiegePower = { 0, 0 };

        // 私有計時器
        private double _restockAcc;
        private double[] _aiAcc = { 0, 0 };
        private double _warAcc;
        private double _zSmooth = 50.0;
        private bool _sprintAnnounced;
        private double _nextBidAt = Balance.SealedBidFirstAt;
        private int _nextBidId = 1;
        private double _nextExclAt = Balance.ExclAuctionFirstAt;
        private int _nextExclId = 1;
        private int _nextOrderId = 1;
        private int _nextItemId = 1;
        private Rng _rng;
        /// <summary>
        /// v2.7 抽任務卡專用的獨立亂數源。
        /// ⚠️ 絕對不能借用 _rng：抽卡會消耗亂數，等於把整局的炸膛／暗標／炸庫序列全部推移，
        ///    導致「加了任務之後同一顆種子的對局完全不同」——那樣 v2.6 的難度基準（0.69/1.53/2.82/9.25）
        ///    與所有既有回歸數字都不能再對照。獨立來源 = 加任務不動任何既有隨機序列。
        /// </summary>
        private Rng _missionRng;
        private double[] _recentRevenue = { 0, 0 };   // 購買力指示用
        private double[] _recentOffered = { 0, 0 };

        public MatchSim(int playerCount, int seed)
        {
            PlayerCount = Math.Max(1, playerCount);
            _rng = new Rng(seed);
            _missionRng = new Rng(seed * 7919 + 13);   // 獨立序列（見 _missionRng 的說明）
            for (int i = 0; i < PlayerCount; i++)
            {
                var p = new PlayerState { Id = i, Name = "Player " + (i + 1), Cash = Balance.StartingCash };
                Players.Add(p);
            }
            double hs = Balance.HpScale(Math.Max(2, PlayerCount));
            double ss = Balance.StockScale(Math.Max(2, PlayerCount));
            HpMax[0] = HpMax[1] = Balance.BaseHp * hs;
            Hp[0] = HpMax[0]; Hp[1] = HpMax[1];
            for (int m = 0; m < 3; m++)
            {
                MatMax[m] = (int)Math.Round(Balance.MaterialBaseMax[m] * ss);
                MatStock[m] = MatMax[m];
            }
            // 開局先評估一次「當期急需」（此時敵方近期裝備全空 → 走保底常規需求）
            EvaluateUrgent(Faction.Red);
            EvaluateUrgent(Faction.Blue);
            PushEvent(new SimEvent("start"));
        }

        // ====================================================================
        //  v2.7 隱藏個人任務
        // ====================================================================
        /// <summary>
        /// 抽任務卡（主機權威、決定性）。GameFlow 在席位確定（含 IsBot）之後呼叫；
        /// 若沒人呼叫，第一次 Update 會自動補上（_harness / _aiTune 走的就是這條）。
        /// </summary>
        public void AssignMissions()
        {
            if (!Balance.EnableMissions) return;
            bool any = false;
            for (int i = 0; i < Players.Count; i++) if (!Players[i].Missions.Assigned) { any = true; break; }
            if (!any) return;
            MissionBook.Assign(this, _missionRng);
            for (int i = 0; i < Players.Count; i++) Players[i].Missions.Assigned = true;
        }

        /// <summary>每幀：掛單峰值 ＋ 把「✅ 達成即鎖定」的卡釘住（🎲 卡一律留到結算）。</summary>
        private void TickMissions()
        {
            if (!Balance.EnableMissions) return;
            if (!_missionsAssigned)
            {
                AssignMissions();
                _missionsAssigned = true;
            }

            // 掛單峰值（「壓貨」用）
            if (_orderCount.Length < Players.Count) _orderCount = new int[Players.Count];
            for (int i = 0; i < Players.Count; i++) _orderCount[i] = 0;
            for (int i = 0; i < Orders.Count; i++)
            {
                int s = Orders[i].Seller;
                if (s >= 0 && s < _orderCount.Length) _orderCount[s]++;
            }
            for (int i = 0; i < Players.Count; i++)
            {
                var st = Players[i].Missions;
                if (_orderCount[i] > st.PeakOrders) st.PeakOrders = _orderCount[i];
            }

            // ✅ 卡：達成即鎖定
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                var st = p.Missions;
                if (st.Cards == null) continue;
                for (int k = 0; k < st.Cards.Length; k++)
                {
                    if (!st.Cards[k].Locked || st.Cards[k].Done) continue;
                    if (MissionBook.IsMet(this, p, st.Cards[k], null, false))
                        st.Cards[k].Done = true;
                }
            }
        }

        private bool _missionsAssigned;
        private int[] _orderCount = new int[8];

        /// <summary>
        /// 一筆成交的統一記帳點（AiPurchase 與暗標得標都要走這裡）。
        /// 任務的成交類計數器全部集中在這一個地方，避免「兩條成交路徑只記了一條」。
        /// </summary>
        private void RecordSale(PlayerState seller, Faction f, int blueprintId, int price, bool fake)
        {
            if (!Balance.EnableMissions || seller == null) return;
            var m = seller.Missions;
            var bp = Blueprints.Get(blueprintId);

            m.SalesCount++;
            m.Revenue += price;
            m.PriceSum += price;
            m.BasePriceSum += bp.Price;
            if (price > m.MaxSingleSale) m.MaxSingleSale = price;
            if (fake) m.FakeSold++;
            if (blueprintId >= 0 && blueprintId < 6) m.SoldMask |= 1 << blueprintId;
            if (price * 100L <= (long)Math.Round(bp.Price * Balance.MissionCheapSaleRatio) * 100L)
                m.CheapSales++;

            if (T < Balance.MissionEarlyWin) m.SalesEarly++;
            if (T >= Balance.PhaseLength && T < Balance.PhaseLength * 2) m.SalesMid++;
            if (T >= Balance.MissionPreSprintFrom && T < Balance.MissionPreSprintTo) m.SalesPreSprint++;
            if (T >= Balance.MissionFinalFrom) m.SalesFinal++;

            if (UrgentBp[(int)f] == blueprintId) m.UrgentHits++;
            if (ExclActive(f) && ExclOwner[(int)f] == seller.Id) m.ExclSales++;
        }

        /// <summary>任務獎金（結算時才算得出來；對局中一律 0）。</summary>
        public int MissionBonusOf(int playerId)
        {
            var p = P(playerId); if (p == null) return 0;
            return p.Missions.Bonus;
        }

        public int MissionDoneCountOf(int playerId)
        {
            var p = P(playerId); if (p == null) return 0;
            return p.Missions.DoneCount;
        }

        /// <summary>交易財富（現金 ＋ 勝方債券）——不含任務獎金。</summary>
        public long TradeWealthOf(int playerId)
        {
            var p = P(playerId); if (p == null) return 0;
            long w = p.Cash;
            if (WinnerFaction >= 0) w += (long)p.Bonds[WinnerFaction] * Balance.BondPayout;
            return w;
        }

        /// <summary>總分（交易財富 ＋ 任務獎金）——名次就是看這個。</summary>
        public long TotalScoreOf(int playerId)
        {
            var p = P(playerId); if (p == null) return 0;
            if (p.Surrendered) return long.MinValue / 2;
            return TradeWealthOf(playerId) + p.Missions.Bonus;
        }


        public double HpRatio(Faction f) { return HpMax[(int)f] <= 0 ? 0 : Hp[(int)f] / HpMax[(int)f]; }
        public PlayerState P(int id) { return (id >= 0 && id < Players.Count) ? Players[id] : null; }

        public void PushEvent(SimEvent e)
        {
            if (Events.Count < 200) Events.Add(e);
        }

        public List<SimEvent> DrainEvents()
        {
            var copy = new List<SimEvent>(Events);
            Events.Clear();
            return copy;
        }

        // ====================================================================
        //  主更新
        // ====================================================================
        public void Update(double dt)
        {
            if (!Running) return;
            if (dt <= 0) return;
            if (dt > 0.5) dt = 0.5;   // 防止卡頓造成的大跳

            T += dt;

            // 階段切換
            var ph = Balance.PhaseAt(T);
            if (ph != CurPhase)
            {
                CurPhase = ph;
                _urgentForceRefresh = true;      // §3.1：階段切換瞬間立即重算急需
                PushEvent(new SimEvent("phase", (int)ph));
            }

            // 原料補貨
            _restockAcc += dt;
            while (_restockAcc >= Balance.MaterialRestockInterval)
            {
                _restockAcc -= Balance.MaterialRestockInterval;
                Restock();
            }

            // 鍛造完成
            for (int i = 0; i < Players.Count; i++) TickCrafts(Players[i]);

            // AI 採購
            for (int f = 0; f < 2; f++)
            {
                double interval = Balance.AiInterval(Distress((Faction)f));
                _aiAcc[f] += dt;
                while (_aiAcc[f] >= interval)
                {
                    _aiAcc[f] -= interval;
                    AiPurchase((Faction)f);
                }
            }

            // 戰場
            _warAcc += dt;
            while (_warAcc >= Balance.WarTick)
            {
                _warAcc -= Balance.WarTick;
                WarTick();
                if (!Running) return;
            }

            // 當期急需（30 秒鎖定週期 ＋ 重大戰況中斷刷新）
            TickUrgent(dt);

            // 暗標
            TickSealedBid();

            // v2.5 獨家供應權拍賣（開標／得標／失效）
            TickExclusive();

            // 破產救濟
            for (int i = 0; i < Players.Count; i++) TickRelief(Players[i]);

            // v2.7 隱藏個人任務：掛單峰值 ＋ ✅ 卡鎖定
            TickMissions();

            // 購買力統計（每 10 秒滑窗，用累積衰減近似）
            double decay = Math.Exp(-dt / 10.0);
            for (int f = 0; f < 2; f++)
            {
                _recentRevenue[f] *= decay;
                _recentOffered[f] *= decay;
            }

            // 停戰
            if (T >= Balance.MatchDuration)
            {
                Finish(-1);
            }
        }

        private void Restock()
        {
            for (int m = 0; m < 3; m++)
            {
                int add = (int)Math.Round(Balance.MaterialBaseMax[m] * Balance.StockScale(Math.Max(2, PlayerCount)) * Balance.MaterialRestockRatio);
                if (add < 1) add = 1;
                MatStock[m] = Math.Min(MatMax[m], MatStock[m] + add);
            }
        }

        public int MaterialPrice(Mat m, int stockOverride = -1)
        {
            int s = stockOverride >= 0 ? stockOverride : MatStock[(int)m];
            double ratio = MatMax[(int)m] <= 0 ? 1 : (double)s / MatMax[(int)m];
            double scarcity = 1.0 - ratio;
            double price = Balance.MaterialBasePrice[(int)m] * (1.0 + Balance.PriceAlpha * scarcity * scarcity);
            int v = (int)Math.Round(price);
            return v < 1 ? 1 : v;
        }

        // ====================================================================
        //  玩家指令
        // ====================================================================
        public string DoBuyMaterial(int playerId, Mat m, int amount, bool buyMax)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            int idx = (int)m;
            if (buyMax) amount = Math.Max(MatStock[idx], 1);
            if (amount <= 0) return "bad amount";
            amount = Math.Min(amount, MatStock[idx]);
            if (amount <= 0) return "sold out";

            // 逐單位計算成本（買越多越貴）
            int cost = 0; int tmp = MatStock[idx];
            for (int i = 0; i < amount; i++) { cost += MaterialPrice(m, tmp); tmp--; }
            if (buyMax)
            {
                // 買到現金用盡
                cost = 0; tmp = MatStock[idx]; int can = 0;
                for (int i = 0; i < amount; i++)
                {
                    int price = MaterialPrice(m, tmp);
                    if (cost + price > p.Cash) break;
                    cost += price; tmp--; can++;
                }
                amount = can;
                if (amount <= 0) return "not enough cash";
            }
            if (cost > p.Cash) return "not enough cash";

            p.Cash -= cost;
            p.Materials[idx] += amount;
            MatStock[idx] -= amount;
            p.Missions.MatSpend += cost;
            return null;
        }

        public string DoStartCraft(int playerId, int blueprintId, bool fake)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            var bp = Blueprints.Get(blueprintId);
            if (Balance.PhaseIndex(CurPhase) + 1 < bp.Phase) return "locked";

            int used = p.Crafts.Count;
            if (used >= p.CraftSlots) return "no free slot";

            int iron = bp.Iron, powder = bp.Powder, mana = bp.Mana;
            if (fake)
            {
                iron = HalfCeil(iron); powder = HalfCeil(powder); mana = HalfCeil(mana);
            }
            if (p.Materials[0] < iron || p.Materials[1] < powder || p.Materials[2] < mana) return "not enough material";

            p.Materials[0] -= iron; p.Materials[1] -= powder; p.Materials[2] -= mana;
            int slot = FreeSlot(p);
            p.Crafts.Add(new CraftJob
            {
                BlueprintId = blueprintId,
                Fake = fake,
                EndTime = T + bp.CraftTime * (fake ? 0.6 : 1.0),
                Slot = slot
            });
            return null;
        }

        private static int HalfCeil(int v)
        {
            if (v <= 0) return 0;
            int h = (int)Math.Ceiling(v * 0.5);
            return h < 1 ? 1 : h;
        }

        private int FreeSlot(PlayerState p)
        {
            bool[] taken = new bool[4];
            for (int i = 0; i < p.Crafts.Count; i++)
                if (p.Crafts[i].Slot >= 0 && p.Crafts[i].Slot < 4) taken[p.Crafts[i].Slot] = true;
            for (int i = 0; i < 4; i++) if (!taken[i]) return i;
            return 0;
        }

        private void TickCrafts(PlayerState p)
        {
            for (int i = p.Crafts.Count - 1; i >= 0; i--)
            {
                if (T >= p.Crafts[i].EndTime)
                {
                    var job = p.Crafts[i];
                    p.Crafts.RemoveAt(i);
                    var item = new Item
                    {
                        Id = _nextItemId++,
                        BlueprintId = job.BlueprintId,
                        Fake = job.Fake,
                        Owner = p.Id
                    };
                    p.Items.Add(item);
                    p.Missions.CraftCount++;
                    PushEvent(new SimEvent("craft", p.Id, job.BlueprintId, job.Fake ? 1 : 0));
                }
            }
        }

        public Item FindItem(int playerId, int itemId)
        {
            var p = P(playerId); if (p == null) return null;
            for (int i = 0; i < p.Items.Count; i++)
                if (p.Items[i].Id == itemId && p.Items[i].Owner == playerId && !p.Items[i].InArsenal) return p.Items[i];
            return null;
        }

        public bool IsItemBusy(int itemId)
        {
            for (int i = 0; i < Orders.Count; i++) if (Orders[i].ItemId == itemId) return true;
            if (Bid.Active)
            {
                for (int i = 0; i < BidEntries.Count; i++)
                {
                    var e = BidEntries[i];
                    for (int k = 0; k < e.ItemIds.Length; k++) if (e.ItemIds[k] == itemId) return true;
                }
            }
            return false;
        }

        public string DoListOrder(int playerId, int itemId, Faction target, int price)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (price <= 0) return "bad price";
            if (p.IsBlacklisted(target, T)) return "blacklisted";
            // v2.5 獨家供應權：被別人包場期間不准掛該國的單。
            // 掛了不會成交＝玩家以為系統壞了，所以直接擋下來並由 UI 說明原因（§8.4）。
            if (ExclActive(target) && ExclOwner[(int)target] != playerId) return "exclusive";
            if (IsItemBusy(itemId)) return "item busy";
            var item = FindItem(playerId, itemId);
            if (item == null) return "no item";
            int mine = 0;
            for (int i = 0; i < Orders.Count; i++) if (Orders[i].Seller == playerId) mine++;
            if (mine >= Balance.MaxOrders) return "too many orders";

            Orders.Add(new Order
            {
                Id = _nextOrderId++,
                Seller = playerId,
                Target = target,
                ItemId = itemId,
                BlueprintId = item.BlueprintId,
                Price = price,
                ListedAt = T
            });
            return null;
        }

        public string DoCancelOrder(int playerId, int orderId)
        {
            for (int i = 0; i < Orders.Count; i++)
            {
                if (Orders[i].Id == orderId)
                {
                    if (Orders[i].Seller != playerId) return "not yours";
                    Orders.RemoveAt(i);
                    return null;
                }
            }
            return "no order";
        }

        // ---- 債券 ----
        public int BondPrice(Faction f)
        {
            double qRed = 0, qBlue = 0;
            for (int i = 0; i < Players.Count; i++) { qRed += Players[i].Bonds[0]; qBlue += Players[i].Bonds[1]; }
            double rHp = (Hp[0] + Hp[1]) <= 0 ? 0.5 : Hp[0] / (Hp[0] + Hp[1]);
            double delta = Clamp(Balance.BondSlipPerBond * (qRed - qBlue), -Balance.BondSlipClamp, Balance.BondSlipClamp);
            double v = (f == Faction.Red) ? (rHp + delta) : ((1 - rHp) - delta);
            int price = (int)Math.Round(1000.0 * v);
            return (int)Clamp(price, Balance.BondPriceMin, Balance.BondPriceMax);
        }

        public int BondSellPrice(Faction f) { return (int)Math.Round(BondPrice(f) * Balance.BondSellRatio); }

        /// <summary>UI 顯示價：被散播謠言時對「非發動者」顯示假價。</summary>
        public int BondPriceShown(Faction f, int viewerId)
        {
            int real = BondPrice(f);
            if (T < RumorUntil[(int)f]) return (int)Math.Round(real * Balance.RumorPriceMul);
            return real;
        }

        public string DoBuyBond(int playerId, Faction f, int amount)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (amount <= 0) return "bad amount";
            int cap = p.BondCap((int)f);
            if (p.Bonds[(int)f] + amount > cap) return "cap reached";
            int cost = 0;
            for (int i = 0; i < amount; i++) cost += BondPrice(f);
            if (cost > p.Cash) return "not enough cash";
            p.Cash -= cost;
            p.Bonds[(int)f] += amount;
            // v2.7 任務：債券買入成本與「抄底」次數（買入價 ≤ 350G）
            p.Missions.BondBuys += amount;
            p.Missions.BondBuyCost += cost;
            if (BondPrice(f) <= Balance.MissionCheapBondPrice) p.Missions.CheapBondBuys += amount;
            return null;
        }

        public string DoSellBond(int playerId, Faction f, int amount)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (amount <= 0) return "bad amount";
            if (p.Bonds[(int)f] < amount) return "not enough bonds";
            int gain = 0;
            for (int i = 0; i < amount; i++) gain += BondSellPrice(f);
            p.Bonds[(int)f] -= amount;
            p.Cash += gain;
            p.Missions.BondSellRevenue += gain;
            return null;
        }

        // ---- 暗算 ----
        public string DoSabotage(int playerId, int skill, int targetId, Faction targetFaction)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (T < p.SabotageCooldownUntil) return "cooldown";

            if (skill == 0 || skill == 1)
            {
                if (targetId == playerId) return "self target";
                var tgt = P(targetId); if (tgt == null || !tgt.Online) return "no target";
                if (tgt.HasShield(T)) return "shielded";
                if (skill == 0)
                {
                    var pool = new List<Order>();
                    for (int i = 0; i < Orders.Count; i++)
                        if (Orders[i].Seller == targetId && Orders[i].Target == targetFaction) pool.Add(Orders[i]);
                    if (pool.Count == 0) return "no orders";
                    if (p.Cash < Balance.CostInspector) return "not enough cash";
                    p.Cash -= Balance.CostInspector;
                    p.SabotageCooldownUntil = T + Balance.SabotageCooldown;
                    var pick = pool[_rng.Next(pool.Count)];
                    var item = FindItem(pick.Seller, pick.ItemId);
                    bool caught = item != null && item.Fake;
                    if (caught)
                    {
                        int sellerId = pick.Seller;
                        if (item != null) item.Owner = -1;
                        Orders.Remove(pick);
                        var seller = P(sellerId);
                        if (seller != null) Expose(seller, targetFaction, true);
                        PushEvent(new SimEvent("inspector_hit", playerId, sellerId, (int)targetFaction));
                    }
                    else
                    {
                        p.Cash -= Balance.InspectorWrongFine;
                        PushEvent(new SimEvent("inspector_miss", playerId, targetId, (int)targetFaction));
                    }
                    tgt.ShieldUntil = T + Balance.ShieldDuration;
                    PushEvent(new SimEvent("shield", targetId));
                    return null;
                }
                else
                {
                    if (p.Cash < Balance.CostSpy) return "not enough cash";
                    p.Cash -= Balance.CostSpy;
                    p.SabotageCooldownUntil = T + Balance.SabotageCooldown;
                    p.SpyTarget = targetId;
                    p.SpyBonds[0] = tgt.Bonds[0];
                    p.SpyBonds[1] = tgt.Bonds[1];
                    p.SpyUntil = T + 10.0;
                    tgt.ShieldUntil = T + Balance.ShieldDuration;
                    PushEvent(new SimEvent("spy", playerId, targetId));
                    PushEvent(new SimEvent("shield", targetId));
                    return null;
                }
            }
            else
            {
                if (p.Cash < Balance.CostRumor) return "not enough cash";
                p.Cash -= Balance.CostRumor;
                p.SabotageCooldownUntil = T + Balance.SabotageCooldown;
                RumorUntil[(int)targetFaction] = T + Balance.RumorDuration;
                PushEvent(new SimEvent("rumor", playerId, (int)targetFaction));
                return null;
            }
        }

        /// <summary>曝光：黑名單該國 45 秒，並讓另一國懷疑度 +25。</summary>
        private void Expose(PlayerState seller, Faction f, bool force)
        {
            seller.BlacklistUntil[(int)f] = T + Balance.BlacklistDuration;
            seller.Suspicion[(int)f] = 0f;
            seller.Missions.ExposureCount++;
            int other = 1 - (int)f;
            seller.Suspicion[other] = Math.Min(100f, seller.Suspicion[other] + (float)Balance.CrossFactionSuspicion);
            PushEvent(new SimEvent("exposed", seller.Id, (int)f));
        }

        // ====================================================================
        //  v2.5 戰爭市場：A. 軍費注資（匿名）
        //  規格：Assets/Design/v2.5_WarMarket.md §3
        // ====================================================================
        /// <summary>最後 30 秒禁止任何干預（§1.3-5、§10.1 第 14 條）。</summary>
        public bool WarMarketLocked
        {
            get { return T >= Balance.MatchDuration - Balance.WarMarketLockout; }
        }

        private static int WarKey(Faction f, int item) { return (int)f * 3 + item; }

        public bool FundActive(Faction f, int item)
        {
            return Balance.EnableWarMarket && Balance.EnableFund && T < FundLeft[WarKey(f, item)];
        }

        public double FundRemaining(Faction f, int item)
        {
            double left = FundLeft[WarKey(f, item)] - T;
            return left > 0 ? left : 0;
        }

        /// <summary>連注後的實際價格（UI 顯示「按下去要付多少」用）。</summary>
        public int FundCostFor(Faction f, int item)
        {
            int k = WarKey(f, item);
            int stack = T < FundDecayAt[k] ? FundStack[k] : 0;
            return Balance.FundCost(item, stack);
        }

        public string DoFundWar(int playerId, Faction f, int item)
        {
            if (!Balance.EnableWarMarket || !Balance.EnableFund) return "disabled";
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (item < 0 || item > 2) return "bad item";
            if (WarMarketLocked) return "too late";
            if (T < p.FundCooldownUntil) return "cooldown";

            int k = WarKey(f, item);
            int stack = T < FundDecayAt[k] ? FundStack[k] : 0;
            int cost = Balance.FundCost(item, stack);
            if (p.Cash < cost) return "not enough cash";

            p.Cash -= cost;
            p.FundCooldownUntil = T + Balance.FundPersonalCooldown;

            // ★效果不疊加，只延長時間（§3.2 硬性規定）：
            //   連注兩次軍餉的倍率仍是 ×1.10，不會變成 ×1.21。
            double dur = Balance.FundDurationOf(item);
            double end = Math.Max(FundLeft[k], T + dur);
            FundLeft[k] = end;
            FundStack[k] = Math.Min(Balance.FundStackCap, stack + 1);
            FundDecayAt[k] = end + Balance.FundStackDecay;

            // 城防：注資瞬間補血（不超過上限）
            if (item == Balance.FundItemFortify)
                Hp[(int)f] = Math.Min(HpMax[(int)f], Hp[(int)f] + HpMax[(int)f] * Balance.FundFortifyInstantFrac);

            // 匿名：事件不帶 playerId（§4.4「任何會洩漏注資者身份的欄位都不准進公開快照」）
            p.Missions.FundCount++;
            PushEvent(new SimEvent("fund", (int)f, item, cost));
            return null;
        }

        // ====================================================================
        //  v2.5 戰爭市場：B. 破壞合約（匿名）
        //  規格：§4
        // ====================================================================
        public bool WSabActive(Faction f, int item)
        {
            return Balance.EnableWarMarket && Balance.EnableWarSabotage && T < WSabLeft[WarKey(f, item)];
        }

        public double WSabRemaining(Faction f, int item)
        {
            double left = WSabLeft[WarKey(f, item)] - T;
            return left > 0 ? left : 0;
        }

        public string DoWarSabotage(int playerId, int item, Faction f)
        {
            if (!Balance.EnableWarMarket || !Balance.EnableWarSabotage) return "disabled";
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (item < 0 || item > 2) return "bad item";
            if (WarMarketLocked) return "too late";
            if (T < p.WSabCooldownUntil) return "cooldown";

            int cost = Balance.WSabCost(item);
            if (p.Cash < cost) return "not enough cash";
            if (item == Balance.WSabItemRaidArsenal && Arsenal[(int)f].Count <= 0) return "no arsenal";

            p.Cash -= cost;
            p.WSabCooldownUntil = T + Balance.WSabCooldown;

            int k = WarKey(f, item);
            if (item == Balance.WSabItemCutSupply)
            {
                WSabLeft[k] = Math.Max(WSabLeft[k], T + Balance.WSabCutSupplyDur);
            }
            else if (item == Balance.WSabItemBribeGuard)
            {
                WSabLeft[k] = Math.Max(WSabLeft[k], T + Balance.WSabBribeGuardDur);
            }
            else
            {
                // 炸軍械庫：只炸「已買進該國軍備庫」的成品，不准動玩家倉庫（§4.2）
                var pool = Arsenal[(int)f];
                int n = Math.Min(Balance.WSabRaidDestroy, pool.Count);
                for (int i = 0; i < n; i++)
                {
                    int pick = _rng.Next(pool.Count);
                    pool[pick].Owner = -1;   // 銷毀：與假貨被抓的處理一致，避免炸膛時回頭追已銷毀的賣家
                    pool.RemoveAt(pick);
                }
            }

            p.Missions.WSabCount++;
            PushEvent(new SimEvent("wsab", (int)f, item, cost));   // 匿名
            return null;
        }

        // ====================================================================
        //  v2.5 戰爭市場：C. 獨家供應權（公開指名）
        //  規格：§5
        // ====================================================================
        public bool ExclActive(Faction f)
        {
            return Balance.EnableWarMarket && Balance.EnableExclusive
                   && T < ExclLeft[(int)f] && ExclOwner[(int)f] >= 0;
        }

        public double ExclRemaining(Faction f)
        {
            double left = ExclLeft[(int)f] - T;
            return left > 0 ? left : 0;
        }

        public ExclAuction AuctionOf(Faction f)
        {
            for (int i = 0; i < ExclAuctions.Count; i++)
                if (ExclAuctions[i].Target == f) return ExclAuctions[i];
            return null;
        }

        /// <summary>我對這一標的出過多少錢（0 = 沒投）。只有本人看得到（§7.2）。</summary>
        public int MyExclBid(int playerId, Faction f)
        {
            for (int i = 0; i < ExclEntries.Count; i++)
                if (ExclEntries[i].PlayerId == playerId && ExclEntries[i].Target == f)
                    return ExclEntries[i].Price;
            return 0;
        }

        public string DoBidExclusive(int playerId, Faction f, int price)
        {
            if (!Balance.EnableWarMarket || !Balance.EnableExclusive) return "disabled";
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (WarMarketLocked) return "too late";
            var auc = AuctionOf(f);
            if (auc == null || T > auc.EndTime) return "no auction";
            if (price < Balance.ExclBasePrice) return "too low";
            if (p.Cash < price) return "not enough cash";
            if (MyExclBid(playerId, f) > 0) return "already bid";

            ExclEntries.Add(new ExclEntry { PlayerId = playerId, Target = f, Price = price, SubmittedAt = T });
            PushEvent(new SimEvent("excl_bid", (int)f, playerId, price));
            return null;
        }

        private void TickExclusive()
        {
            if (!Balance.EnableWarMarket || !Balance.EnableExclusive) return;

            // 1) 到期的標的開標：最高價者得標（同價則較早提交者）
            for (int i = ExclAuctions.Count - 1; i >= 0; i--)
            {
                var auc = ExclAuctions[i];
                if (T < auc.EndTime) continue;
                ExclAuctions.RemoveAt(i);

                ExclEntry best = null;
                for (int j = 0; j < ExclEntries.Count; j++)
                {
                    var e = ExclEntries[j];
                    if (e.Target != auc.Target) continue;
                    if (best == null || e.Price > best.Price ||
                        (e.Price == best.Price && e.SubmittedAt < best.SubmittedAt)) best = e;
                }

                var winner = best == null ? null : P(best.PlayerId);
                // 流標：沒人投、得標者離線、或付不出錢（現金在投標後被花掉）
                if (winner == null || !winner.Online || winner.Surrendered || winner.Cash < best.Price)
                {
                    LastExclResult = new[] { "void:" + (int)auc.Target };
                    PushEvent(new SimEvent("excl_void", (int)auc.Target));
                    continue;
                }

                winner.Cash -= best.Price;
                ExclOwner[(int)auc.Target] = winner.Id;
                ExclLeft[(int)auc.Target] = T + Balance.ExclDuration;
                winner.Missions.ExclWins++;
                LastExclResult = new[] { "win:" + (int)auc.Target + ":" + winner.Id + ":" + best.Price };
                PushEvent(new SimEvent("excl_win", (int)auc.Target, winner.Id, best.Price));
            }

            // 2) 清掉已結束標的的出價（私密資料，不留在記憶體裡過期）
            ExclEntries.RemoveAll(e => AuctionOf(e.Target) == null);

            // 3) 開新拍賣（紅、藍兩個標的同時開，一次拍兩個）
            if (T >= _nextExclAt && ExclAuctions.Count == 0)
            {
                _nextExclAt = T + Balance.ExclAuctionEvery;
                int id = _nextExclId++;
                double close = T + Balance.ExclAuctionWindow;
                ExclAuctions.Add(new ExclAuction { EventId = id, Target = Faction.Red, StartTime = T, EndTime = close });
                ExclAuctions.Add(new ExclAuction { EventId = id, Target = Faction.Blue, StartTime = T, EndTime = close });
                PushEvent(new SimEvent("excl_open", id, (int)Math.Round(close - T)));
            }

            // 4) 失效條件（§5.3）：時間到、得標者離線／投降、被該國黑名單
            for (int f = 0; f < 2; f++)
            {
                if (ExclOwner[f] < 0) continue;
                if (T < ExclLeft[f])
                {
                    var owner = P(ExclOwner[f]);
                    bool dead = owner == null || !owner.Online || owner.Surrendered
                                || owner.IsBlacklisted((Faction)f, T);
                    if (!dead) continue;
                }
                ExclOwner[f] = -1;
                ExclLeft[f] = 0;
                PushEvent(new SimEvent("excl_expire", f));
            }
        }

        // ---- 投降 ----
        public void DoSurrender(int playerId)
        {
            var p = P(playerId); if (p == null) return;
            p.Surrendered = true;
            p.Online = false;
            PushEvent(new SimEvent("surrender", playerId));
            // 「只剩 1 個真人就直接結算」——電腦商人（IsBot）不算人頭，
            // 否則投降後會留下無人觀看的空局繼續跑到 600 秒。
            int online = 0;
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].Online && !Players[i].Surrendered && !Players[i].IsBot) online++;
            if (online <= 1) Finish(-1);
        }

        public void SetOnline(int playerId, bool online)
        {
            var p = P(playerId); if (p == null) return;
            p.Online = online;
            int n = 0;
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].Online && !Players[i].IsBot) n++;
            if (n == 0) Finish(-1);
        }

        // ====================================================================
        //  AI 採購（§4.3）
        // ====================================================================
        /// <summary>該國吃緊程度 0..1（戰線位置 70% + 主城血量 30%）。</summary>
        public double Distress(Faction f)
        {
            return Balance.Distress(Z, HpRatio(f), f == Faction.Red);
        }

        /// <summary>候選掛單＋採購分數（急需時分數 ×1.35，§3.3）。</summary>
        private class Candidate
        {
            public Order O;
            public double Score;
        }

        private void AiPurchase(Faction f)
        {
            double distress = Distress(f);
            double perWave = Balance.PhaseBudget[(int)CurPhase]
                             * Balance.BudgetScale(Math.Max(2, PlayerCount))
                             * Balance.BudgetDistressMul(distress);
            // v2.5 斷糧道：只砍預算，不砍願付單價上限 →
            // 缺糧的國家依然願意付高價，賣給它仍然值得（這是「兩頭賺」的張力，不准「順手修好」）
            if (WSabActive(f, Balance.WSabItemCutSupply)) perWave *= Balance.WSabCutSupplyMul;
            AiBudget[(int)f] = Math.Min(AiBudget[(int)f] + perWave, perWave * Balance.AiBudgetCarryMul);
            if (AiBudget[(int)f] <= 0) return;

            double ceilingMul = Balance.PayCeilingMul(distress);
            int urgentBp = UrgentBp[(int)f];   // §3.3：當期急需軍火

            // 收集可買訂單
            var candidates = new List<Candidate>();
            for (int i = 0; i < Orders.Count; i++)
            {
                var o = Orders[i];
                if (o.Target != f) continue;
                var seller = P(o.Seller);
                if (seller == null || !seller.Online) continue;
                if (seller.IsBlacklisted(f, T)) continue;
                // v2.5 獨家供應權：不是得標者的訂單「不成交但留在市場上」（§5.3）；
                // 時間到自動恢復，不准把別人的商品刪掉。
                bool excl = ExclActive(f);
                bool isExclOwner = excl && o.Seller == ExclOwner[(int)f];
                if (excl && !isExclOwner) continue;
                var bp = Blueprints.Get(o.BlueprintId);
                double ceiling = bp.Price * ceilingMul;
                if (isExclOwner) ceiling *= Balance.ExclCeilingBonus;   // 得標者願付上限 ×1.15
                double score = bp.PowerMul / Math.Max(1, o.Price);
                if (o.BlueprintId == urgentBp)
                {
                    ceiling *= Balance.UrgentPriceBonus;      // 願付單價上限 +20%
                    score *= Balance.UrgentScoreBonus;        // 採購優先權重 +35%
                }
                if (o.Price > ceiling) continue;
                candidates.Add(new Candidate { O = o, Score = score });
                _recentOffered[(int)f] += o.Price;
            }
            if (candidates.Count == 0) return;

            candidates.Sort((a, b) =>
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return a.O.Id.CompareTo(b.O.Id);   // 同分仍以 OrderId 較小者優先
            });

            for (int i = 0; i < candidates.Count; i++)
            {
                var o = candidates[i].O;

                if (o.Price > AiBudget[(int)f]) continue;
                var seller = P(o.Seller);
                if (seller == null) continue;
                var item = FindItem(o.Seller, o.ItemId);
                if (item == null) continue;

                AiBudget[(int)f] -= o.Price;
                seller.Cash += o.Price;
                seller.Volume[(int)f] += o.Price;
                RecordSale(seller, f, o.BlueprintId, o.Price, item.Fake);
                item.InArsenal = true;                // 已離開玩家倉庫
                Arsenal[(int)f].Add(item);            // Owner 仍保留賣家，供炸膛追究
                Orders.Remove(o);
                _recentRevenue[(int)f] += o.Price;
                PushEvent(new SimEvent("sale", seller.Id, (int)f, o.Price));
                if (AiBudget[(int)f] <= 0) break;
            }
        }

        // ====================================================================
        //  戰場結算（§4.8 ＋ v2.4 §2.3 單兵戰力接線）
        // ====================================================================
        /// <summary>一名士兵這一波的結算結果。</summary>
        private struct Slot
        {
            public int Bp;        // 裝備藍圖；-1 = 空手
            public bool Alive;    // 未炸膛（空手也算活著）
            public bool Cannon;
            public double Power;  // 最終戰力
        }

        private void WarTick()
        {
            var slotsR = BuildSlots(Faction.Red);
            var slotsB = BuildSlots(Faction.Blue);

            // 步驟 2：對位剋制（只有雙方該槽位都存活且未炸膛才判定）
            ApplyCounter(slotsR, slotsB);
            ApplyCounter(slotsB, slotsR);

            // 步驟 3：據點數（魔導雷射讓敵方有效據點數減半）→ 場景特化 ＋ 據點加成
            int or = 0, ob = 0;
            for (int i = 0; i < Outposts.Length; i++) { if (Outposts[i] == 1) or++; else if (Outposts[i] == 2) ob++; }
            double effR = or * (HasAliveLaser(slotsB) ? Balance.LaserEnemyOutpostMul : 1.0);
            double effB = ob * (HasAliveLaser(slotsR) ? Balance.LaserEnemyOutpostMul : 1.0);
            // v2.5 賄賂守將：該國有效據點歸 0。
            // 只取消「自己的據點加成」；敵方魔導雷射讓「我方據點減半」的判定照算（§4.2）。
            if (WSabActive(Faction.Red, Balance.WSabItemBribeGuard)) effR = 0;
            if (WSabActive(Faction.Blue, Balance.WSabItemBribeGuard)) effB = 0;
            ApplyScene(slotsR, true, effR);
            ApplyScene(slotsB, false, effB);

            double vRed = SumPower(slotsR);
            double vBlue = SumPower(slotsB);
            LastWavePower[0] = vRed;
            LastWavePower[1] = vBlue;
            LastSiegePower[0] = SiegePower(slotsR);
            LastSiegePower[1] = SiegePower(slotsB);

            // 敵我雙方的「最近 8 件上陣裝備」（§3.2 判定急需用；炸膛也算數）
            RecordRecent(Faction.Red, slotsR);
            RecordRecent(Faction.Blue, slotsB);

            double sum = vRed + vBlue;
            double ratio = sum <= 0 ? 0 : (vRed - vBlue) / sum;

            double pushMul = Balance.PhasePushMul[Balance.PhaseIndex(CurPhase)];
            double dz = Balance.PushCoef * pushMul * ratio;

            // 最後 150 秒「全面總攻」：戰線會朝「目前已經領先的一方」一路推到底，
            // 保證 10 分鐘內一定分出勝負（除非戰線完全在中線上，那才會停戰）。
            bool sprint = T >= Balance.MatchDuration - Balance.FinalSprintWarning;
            if (!_sprintAnnounced && sprint)
            {
                _sprintAnnounced = true;
                PushEvent(new SimEvent("sprint"));
            }
            if (sprint)
            {
                dz *= 0.3;   // 總攻期間「兵力差」影響力被壓低，位置領先才是主導
                dz += Balance.ClampD((_zSmooth - 50.0) * 0.45, -Balance.FinalSprintDriftMax, Balance.FinalSprintDriftMax);
            }

            double dzCap = Balance.PushClamp * pushMul + (sprint ? Balance.FinalSprintDriftMax : 0);
            dz = Clamp(dz, -dzCap, dzCap);
            Z = Clamp(Z + dz, 0, 100);
            _zSmooth = _zSmooth * 0.85 + Z * 0.15;

            // 據點歸屬
            for (int i = 0; i < Outposts.Length; i++)
            {
                double pos = Balance.OutpostZ[i];
                if (Z >= pos + Balance.OutpostCaptureOffset) Outposts[i] = 1;
                else if (Z <= pos - Balance.OutpostCaptureOffset) Outposts[i] = 2;
            }

            double siegeMul = Balance.PhaseSiegeMul[Balance.PhaseIndex(CurPhase)];
            bool sprintSiege = T >= Balance.MatchDuration - Balance.FinalSprintWarning;
            double capFrac = sprintSiege ? Balance.FinalSprintSiegeCap : Balance.SiegeMaxHpFraction;

            // 步驟 4：攻城傷害（火砲貢獻額外 ×1.40）
            if (Z <= Balance.CastleRedZ)
            {
                double dmg = Math.Min(LastSiegePower[1] * Balance.SiegeCoef * siegeMul, HpMax[0] * capFrac);
                Hp[0] = Math.Max(0, Hp[0] - dmg);
                PushEvent(new SimEvent("siege", 0, (int)dmg));
                if (Hp[0] <= 0) { Finish(1); return; }
            }
            if (Z >= Balance.CastleBlueZ)
            {
                double dmg = Math.Min(LastSiegePower[0] * Balance.SiegeCoef * siegeMul, HpMax[1] * capFrac);
                Hp[1] = Math.Max(0, Hp[1] - dmg);
                PushEvent(new SimEvent("siege", 1, (int)dmg));
                if (Hp[1] <= 0) { Finish(0); return; }
            }

            // v2.5 城防：每波回血。一定排在攻城之後 →
            // 補血不能阻止該波城破（§10.1 第 6 條），上面的 Finish 已經 return 走了。
            for (int f = 0; f < 2; f++)
            {
                if (!FundActive((Faction)f, Balance.FundItemFortify)) continue;
                Hp[f] = Math.Min(HpMax[f], Hp[f] + HpMax[f] * Balance.FundFortifyHealFrac);
            }
        }

        /// <summary>步驟 1：基礎戰力（會消耗軍備庫 FIFO 的軍火，並處理假貨炸膛）。</summary>
        private Slot[] BuildSlots(Faction f)
        {
            double phaseMul = Balance.PhasePowerMul[Balance.PhaseIndex(CurPhase)];
            var list = Arsenal[(int)f];
            // v2.5 徵兵令：該波多 1 兵（額外那名一樣要吃 1 件庫存 → 加速消耗該國軍備）
            int extra = FundActive(f, Balance.FundItemLevy) ? 1 : 0;
            int slotCount = Balance.UnitsPerWave + extra;
            int take = Math.Min(slotCount, list.Count);
            bool backfireThisWave = false;
            var slots = new Slot[slotCount];

            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].Bp = -1;
                slots[i].Alive = true;
                if (i >= take)
                {
                    // 沒有軍火的士兵空手上陣
                    slots[i].Power = Balance.SolderBasePower * phaseMul * Balance.UnarmedMul;
                    continue;
                }

                var item = list[0];
                list.RemoveAt(0);
                var bp = Blueprints.Get(item.BlueprintId);
                slots[i].Bp = bp.Id;
                slots[i].Cannon = bp.Id == 3;

                if (item.Fake && _rng.Chance(Balance.FakeBackfireChance))
                {
                    backfireThisWave = true;
                    slots[i].Alive = false;
                    slots[i].Power = 0;
                    var seller = P(item.Owner);
                    if (seller != null)
                    {
                        seller.Suspicion[(int)f] += (float)Balance.SuspicionPerBackfire;
                        if (item.FromSealedBid) seller.Suspicion[(int)f] += (float)Balance.SuspicionPerSealedFake;
                        if (seller.Suspicion[(int)f] >= 100f) Expose(seller, f, false);
                    }
                    PushEvent(new SimEvent("backfire", (int)f, item.Owner, item.Id));
                }
                else
                {
                    slots[i].Power = Balance.SolderBasePower * phaseMul * bp.PowerMul;
                }
                item.Owner = -1;
            }

            // 反傷：同波另一名士兵戰力 ×0.7
            if (backfireThisWave)
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Alive) slots[i].Power *= Balance.FakeBackfireDoublePenalty;

            // v2.5 軍餉：該國全兵戰力 ×1.10。
            // 放在這裡與「Counter 之後、據點加成之前」數學等價（都是純量相乘；
            // 唯一有順序性的是 ApplyScene 裡的據點加成與雷射例外，那一步在後面才做）。
            if (FundActive(f, Balance.FundItemMorale))
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Alive) slots[i].Power *= Balance.FundMoraleMul;

            return slots;
        }

        /// <summary>步驟 2：同槽位互相剋制（獨立查表，只看雙方是否都存活）。</summary>
        private static void ApplyCounter(Slot[] mine, Slot[] theirs)
        {
            int n = Math.Min(mine.Length, theirs.Length);
            for (int i = 0; i < n; i++)
            {
                if (!mine[i].Alive || !theirs[i].Alive) continue;
                mine[i].Power *= Balance.CounterMul(mine[i].Bp, theirs[i].Bp);
            }
        }

        private static bool HasAliveLaser(Slot[] slots)
        {
            for (int i = 0; i < slots.Length; i++) if (slots[i].Alive && slots[i].Bp == 5) return true;
            return false;
        }

        /// <summary>步驟 3：場景特化（圓盾守城 / 火砲壓境）＋ 據點加成。</summary>
        private void ApplyScene(Slot[] slots, bool isRedFaction, double effectiveOutposts)
        {
            double outpostMul = 1.0 + Balance.OutpostPowerBonus * effectiveOutposts;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].Alive) continue;
                double p = slots[i].Power;
                if (slots[i].Bp == 1 && Balance.InOwnDefendZone(Z, isRedFaction)) p *= Balance.ShieldDefendBonus;
                if (slots[i].Bp == 3 && Balance.InPushZone(Z, isRedFaction)) p *= Balance.CannonPushBonus;
                // 魔導雷射：無視據點加成（破陣特化）
                if (slots[i].Bp != 5) p *= outpostMul;
                slots[i].Power = p;
            }
        }

        private static double SumPower(Slot[] slots)
        {
            double v = 0;
            for (int i = 0; i < slots.Length; i++) v += slots[i].Power;
            return v;
        }

        /// <summary>步驟 4：攻城時的戰力（存活火砲的貢獻額外 ×1.40）。</summary>
        private static double SiegePower(Slot[] slots)
        {
            double v = 0;
            for (int i = 0; i < slots.Length; i++)
                v += slots[i].Power * (slots[i].Alive && slots[i].Cannon ? Balance.CannonSiegeBonus : 1.0);
            return v;
        }

        // ====================================================================
        //  v2.4 當期急需（§3）
        // ====================================================================
        private void RecordRecent(Faction f, Slot[] slots)
        {
            int fi = (int)f;
            for (int i = 0; i < slots.Length; i++)
            {
                _recentEquip[fi][_recentHead[fi]] = slots[i].Bp;
                _recentHead[fi] = (_recentHead[fi] + 1) % Balance.UrgentRecentWindow;
                if (_recentCount[fi] < Balance.UrgentRecentWindow) _recentCount[fi]++;
            }
        }

        private int CountRecent(Faction f, int bpA, int bpB = -2)
        {
            int fi = (int)f, n = 0;
            for (int i = 0; i < _recentCount[fi]; i++)
            {
                int v = _recentEquip[fi][i];
                if (v == bpA || (bpB != -2 && v == bpB)) n++;
            }
            return n;
        }

        private void TickUrgent(double dt)
        {
            for (int f = 0; f < 2; f++)
            {
                bool refresh = _urgentForceRefresh;
                UrgentTimer[f] -= dt;
                if (UrgentTimer[f] <= 0) refresh = true;

                bool crisis = Balance.InCastleCrisis(Z, f == 0);
                bool breach = Balance.AtEnemyGate(Z, f == 0);
                if (crisis && !_crisisSeen[f]) { _crisisSeen[f] = true; refresh = true; }
                if (breach && !_breachSeen[f]) { _breachSeen[f] = true; refresh = true; }

                if (refresh) EvaluateUrgent((Faction)f);
            }
            _urgentForceRefresh = false;
        }

        /// <summary>§3.2 伺服器自動判定（優先序由上往下匹配）。</summary>
        private void EvaluateUrgent(Faction f)
        {
            int fi = (int)f;
            var e = (Faction)(1 - fi);
            bool red = f == Faction.Red;
            int unlock = Balance.PhaseIndex(CurPhase) + 1;

            int cShield = CountRecent(e, 1);            // 圓盾
            int cFire = CountRecent(e, 3, 5);           // 火砲 ＋ 魔導雷射
            int cAssault = CountRecent(e, 0, 4);        // 鐵劍 ＋ 狂暴藥水
            int cSword = CountRecent(e, 0);             // 純鐵劍

            int bp;
            var tag = UrgentReasonTag.PushFront;

            if (Balance.InCastleCrisis(Z, red))
            {
                // 優先序 1：危機守城
                if (unlock >= 3 && cFire >= 3) { bp = 4; tag = UrgentReasonTag.AntiHeavyFire; }
                else { bp = 1; tag = UrgentReasonTag.DefendCastle; }
            }
            else if (Balance.AtEnemyGate(Z, red) && unlock >= 2)
            {
                // 優先序 2：乘勝破城
                if (unlock >= 3 && cShield >= 2) { bp = 5; tag = UrgentReasonTag.SiegePush; }
                else { bp = 3; tag = UrgentReasonTag.SiegePush; }
            }
            else
            {
                int best = Math.Max(cShield, Math.Max(cFire, cAssault));
                if (best >= 2)
                {
                    // 優先序 3：反制敵軍近期主力（同數量依 Heavy → 火砲/雷射 → 突擊）
                    if (cShield == best)
                    {
                        bp = unlock >= 3 ? 5 : (unlock >= 2 ? 2 : 0);
                        tag = UrgentReasonTag.AntiShield;
                    }
                    else if (cFire == best)
                    {
                        bp = unlock >= 3 ? 4 : 0;
                        tag = UrgentReasonTag.AntiHeavyFire;
                    }
                    else
                    {
                        if (unlock <= 1) bp = 1;
                        else bp = (cAssault > 0 && cSword == cAssault) ? 1 : 2;
                        tag = UrgentReasonTag.AntiRush;
                    }
                }
                else
                {
                    // 優先序 4：保底常規需求
                    bp = unlock >= 3 ? 5 : (unlock >= 2 ? 2 : 0);
                    tag = UrgentReasonTag.PushFront;
                }
            }

            // 保險：絕不掛出尚未解鎖的藍圖
            if (!Blueprints.Unlocked(bp, unlock)) bp = unlock >= 3 ? 5 : (unlock >= 2 ? 2 : 0);

            if (UrgentBp[fi] != bp)
                PushEvent(new SimEvent("urgent", fi, bp, (int)tag));
            UrgentBp[fi] = bp;
            UrgentTag[fi] = (int)tag;
            UrgentTimer[fi] = Balance.UrgentRefreshInterval;
        }


        // ====================================================================
        //  暗標急單（§4.4）
        // ====================================================================
        private void TickSealedBid()
        {
            if (!Bid.Active && T >= _nextBidAt)
            {
                int unlock = Balance.PhaseIndex(CurPhase) + 1;
                var pool = new List<int>();
                for (int i = 0; i < Blueprints.All.Length; i++) if (Blueprints.All[i].Phase <= unlock) pool.Add(i);
                if (pool.Count > 0)
                {
                    Bid = new SealedBid
                    {
                        EventId = _nextBidId++,
                        Active = true,
                        Target = (Faction)_rng.Next(2),
                        BlueprintId = pool[_rng.Next(pool.Count)],
                        Quantity = Balance.SealedBidQuantity,
                        StartTime = T,
                        EndTime = T + Balance.SealedBidWindow
                    };
                    var bp = Blueprints.Get(Bid.BlueprintId);
                    Bid.MaxBudget = (int)Math.Round(bp.Price * Bid.Quantity * Balance.SealedBidPriceMul);
                    BidEntries.Clear();
                    LastBidResult = new string[0];
                    PushEvent(new SimEvent("sealed_open", (int)Bid.Target, Bid.BlueprintId, Bid.MaxBudget));
                }
                _nextBidAt = T + Balance.SealedBidEvery;
            }

            if (Bid.Active && T >= Bid.EndTime)
            {
                ResolveSealedBid();
            }
        }

        public string DoSubmitSealedBid(int playerId, int eventId, int[] itemIds, int totalPrice)
        {
            var p = P(playerId); if (p == null || !p.Online) return "no player";
            if (!Running) return "match over";
            if (!Bid.Active || Bid.EventId != eventId) return "no bid";
            if (T > Bid.EndTime) return "closed";
            for (int i = 0; i < BidEntries.Count; i++) if (BidEntries[i].PlayerId == playerId) return "already bid";
            if (p.IsBlacklisted(Bid.Target, T)) return "blacklisted";
            if (itemIds == null || itemIds.Length != Bid.Quantity) return "wrong quantity";
            if (totalPrice <= 0 || totalPrice > Bid.MaxBudget) return "bad price";
            for (int i = 0; i < itemIds.Length; i++)
            {
                var it = FindItem(playerId, itemIds[i]);
                if (it == null) return "no item";
                if (it.BlueprintId != Bid.BlueprintId) return "wrong blueprint";
                if (IsItemBusy(itemIds[i])) return "item busy";
            }
            BidEntries.Add(new SealedBidEntry { PlayerId = playerId, TotalPrice = totalPrice, ItemIds = itemIds, SubmittedAt = T });
            PushEvent(new SimEvent("sealed_bid_submitted", playerId));
            return null;
        }

        private void ResolveSealedBid()
        {
            var valid = new List<SealedBidEntry>(BidEntries);
            valid.Sort((a, b) =>
            {
                int cmp = a.TotalPrice.CompareTo(b.TotalPrice);
                if (cmp != 0) return cmp;
                return a.SubmittedAt.CompareTo(b.SubmittedAt);
            });

            if (valid.Count > 0)
            {
                var win = valid[0];
                var p = P(win.PlayerId);
                if (p != null)
                {
                    bool anyFake = false;
                    int unit = win.ItemIds.Length > 0 ? win.TotalPrice / win.ItemIds.Length : 0;
                    for (int i = 0; i < win.ItemIds.Length; i++)
                    {
                        var it = FindItem(win.PlayerId, win.ItemIds[i]);
                        if (it == null) continue;
                        if (it.Fake) anyFake = true;
                        it.FromSealedBid = true;
                        it.Owner = p.Id;
                        // 任務記帳：暗標的總價拆成單件價（除不盡的餘數記在第一件）
                        int price = unit + (i == 0 ? win.TotalPrice - unit * win.ItemIds.Length : 0);
                        RecordSale(p, Bid.Target, it.BlueprintId, price, it.Fake);
                        Arsenal[(int)Bid.Target].Add(it);
                    }
                    p.Cash += win.TotalPrice;
                    p.Volume[(int)Bid.Target] += win.TotalPrice;
                    p.Missions.SealedWins++;
                    _recentRevenue[(int)Bid.Target] += win.TotalPrice;
                    LastBidResult = new string[] { "win", win.PlayerId.ToString(), win.TotalPrice.ToString(), anyFake ? "1" : "0" };
                    PushEvent(new SimEvent("sealed_win", win.PlayerId, win.TotalPrice, (int)Bid.Target));
                }
            }
            else
            {
                LastBidResult = new string[] { "none" };
                PushEvent(new SimEvent("sealed_none", (int)Bid.Target));
            }

            Bid.Active = false;
            BidEntries.Clear();
        }

        // ====================================================================
        //  其他
        // ====================================================================
        private void TickRelief(PlayerState p)
        {
            if (!p.Online) return;
            if (p.Cash >= Balance.ReliefThreshold) return;
            if (p.WarehouseTotal() > 0) return;
            if (p.Bonds[0] + p.Bonds[1] > 0) return;
            if (p.Crafts.Count > 0) return;
            for (int i = 0; i < Orders.Count; i++) if (Orders[i].Seller == p.Id) return;
            if (T - p.LastReliefAt < Balance.ReliefInterval) return;
            p.LastReliefAt = T;
            p.Cash += Balance.ReliefCash;
            PushEvent(new SimEvent("relief", p.Id));
        }

        public void Finish(int winnerFaction)
        {
            if (Finished) return;
            Finished = true;
            Running = false;
            WinnerFaction = winnerFaction;

            // (1) 先算「交易排名」（現金 ＋ 勝方債券，不含任務獎金）。
            //     任務裡的「讓人眼紅」判的是這一份排名，不是含獎金的最終名次——
            //     否則會出現「任務獎金把自己推進最後一名」的循環定義。
            int n = Players.Count;
            var tradeRank = new List<int>();
            for (int i = 0; i < n; i++) tradeRank.Add(i);
            tradeRank.Sort((a, b) =>
            {
                long wa = Players[a].Surrendered ? long.MinValue / 2 : TradeWealthOf(a);
                long wb = Players[b].Surrendered ? long.MinValue / 2 : TradeWealthOf(b);
                int cmp = wb.CompareTo(wa);
                return cmp != 0 ? cmp : a.CompareTo(b);      // 同分以座位 id 小者優先（可重現）
            });

            // (2) 逐人逐卡判定（✅ 卡已鎖定的不會失去；🎲 卡看最後結果）
            EvaluateMissions(tradeRank.ToArray());

            // (3) 名次 = 交易財富 ＋ 任務獎金
            var score = new List<KeyValuePair<int, long>>();
            for (int i = 0; i < n; i++)
                score.Add(new KeyValuePair<int, long>(i, TotalScoreOf(i)));
            score.Sort((a, b) =>
            {
                int cmp = b.Value.CompareTo(a.Value);
                return cmp != 0 ? cmp : a.Key.CompareTo(b.Key);
            });
            var rank = new int[score.Count];
            for (int i = 0; i < score.Count; i++) rank[i] = score[i].Key;
            FinalRanking = rank;

            for (int i = 0; i < n; i++)
                if (Players[i].Missions.Bonus > 0)
                    PushEvent(new SimEvent("mission_done", Players[i].Id, Players[i].Missions.Bonus, Players[i].Missions.DoneCount));

            PushEvent(new SimEvent("finish", winnerFaction));
        }

        /// <summary>結算時把三張卡一次判完，算出各自的任務獎金。</summary>
        private void EvaluateMissions(int[] tradeRank)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                var st = p.Missions;
                st.Bonus = 0;
                st.DoneCount = 0;
                st.Evaluated = true;
                if (st.Cards == null) continue;
                for (int k = 0; k < st.Cards.Length; k++)
                {
                    var c = st.Cards[k];
                    bool met;
                    if (c.Locked && c.Done) met = true;             // ✅ 已鎖定，不會失去
                    else met = MissionBook.IsMet(this, p, c, tradeRank, true);
                    c.Done = met;
                    st.Cards[k] = c;
                    if (met) { st.Bonus += Balance.MissionReward(c.Tier); st.DoneCount++; }
                }
                // 投降的人不領任務獎金（名次本來就是最後）
                if (p.Surrendered) { st.Bonus = 0; st.DoneCount = 0; }
            }
        }

        public long WealthOf(int playerId)
        {
            return TradeWealthOf(playerId);
        }

        /// <summary>購買力指示 0..2（0 沒錢 1 普通 2 很有錢）。</summary>
        public int BuyPower(Faction f)
        {
            double offered = _recentOffered[(int)f];
            double revenue = _recentRevenue[(int)f];
            if (offered <= 1) return 1;
            double ratio = revenue / offered;
            if (ratio > 0.6) return 2;
            if (ratio > 0.25) return 1;
            return 0;
        }

        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }
}
