// ============================================================================
//  DealerAi.cs — 電腦軍火商（AI 商人）的單一大腦
//
//  【它解決什麼問題】
//    遊戲原本只有「兩國 AI 在買」，沒有「AI 在賣」。人數不足時只能單人練習，
//    不能「你 ＋ 3 個電腦商人」（這是交付說明 §10 的第 2 條已知限制）。
//    本檔案就是補上那個席位。
//
//  【它怎麼動手】
//    走的是和真人**完全相同**的指令路徑：只透過 MatchSim 的公開查詢讀狀態，
//    只透過 sim.DoXxx 下指令，而且只操作 playerId = Id 這一個玩家。
//    沒有任何後門（不直接改 Cash／Orders／Hp），所以：
//      - 它面對的規則和真人一模一樣（黑名單、包場、上限、冷卻都吃）
//      - 它跑在房主端，客機看不到任何額外資訊
//
//  【打法從哪來】
//    2026-12 的「八家 AI 挑戰賽」（_experiments）由八個大模型各寫一個 AI 軍火商，
//    冠軍是 Gemini（財富中位數 13,768G、決策點 7/7）。這裡是它七個決策點的
//    **重寫版**，不是逐字複製：
//      1. 盯「當期急需」（願付上限 +20%）              → WatchUrgent
//      2. 判斷哪一國會贏，真貨供給贏方、假貨丟給輸方    → EstimateRedWin / RouteByWinner
//      3. 掛單喊到願付上限，只在被壓價時才讓價          → ListWarehouse / Undercut
//      4. 撤掉賣不掉的單並重新喊價                      → ReviewOrders / _reprice
//      5. 依「每秒利潤」補鍛造槽，並壓制同品項堆積      → CraftAndBuy / Concentration
//      6. 邊際控管的假貨（看自己的懷疑度、同時最多 1 件）→ FakeMax / FakeAllowed
//      7. 債券與戰爭市場（注資／破壞／包場）            → ManageBonds / ManageWarMarket
//
//  【為什麼要重寫而不是照抄】
//    冠軍原版的財富比是 14.3 倍（同一條跑道上對標準 Bot）。直接把那個強度塞進
//    家庭遊戲，等於家人永遠贏不了（本專案對 AI 參與者的紅線是 0.7～1.5 倍）。
//    所以重寫成四段難度，每段是一組參數（見 AiKnobs），由 _aiTune 離線量測。
//
//  ⚠️ 純 C#，不依賴 UnityEngine —— 這樣 _aiTune（dotnet console）可以直接編譯量測，
//     不需要開 Unity。任何 UnityEngine 型別都不准出現在這個檔案裡。
// ============================================================================
using System;
using System.Collections.Generic;

namespace Profiteer.Sim
{
    /// <summary>電腦商人的強度。數字順序就是由弱到強，UI 直接拿來當索引。</summary>
    public enum AiSkill
    {
        Easy = 0,        // 新手：動作慢、不盯急需、便宜賣、不賣假貨、不碰債券與戰爭市場
        Normal = 1,      // 一般：會盯急需、會讓價搶單、會押債券、會投暗標
        Hard = 2,        // 困難：會判斷勝方並把真貨餵給它、會賣假貨、會注資
        Champion = 3     // 冠軍：全部打開（含破壞合約與包場），反應最快
    }

    /// <summary>一段難度 = 一組參數。刻意做成 struct，讓「難度差異」是表格而不是散落的 if。</summary>
    public struct AiKnobs
    {
        /// <summary>思考間隔（秒）。愈長愈弱：撤單、改價、補鍛造槽都會慢半拍。</summary>
        public double Think;
        /// <summary>掛單超過幾秒還沒成交就撤單重掛。</summary>
        public double StaleSecs;
        /// <summary>會不會為了搶單壓價（把 Power/Price 壓到對手之上）。</summary>
        public bool Undercut;
        /// <summary>有沒有在盯兩國的「當期急需」（願付上限 +20%）。</summary>
        public bool WatchUrgent;
        /// <summary>會不會判斷勝方，把真貨餵給它、假貨丟給另一國。</summary>
        public bool RouteByWinner;
        /// <summary>同時最多幾件假貨在手上（0 = 完全不賣假貨）。</summary>
        public int FakeMax;
        /// <summary>會不會買債券。</summary>
        public bool UseBonds;
        /// <summary>買債券所需的最低勝率門檻（愈低愈敢押）。</summary>
        public double BondMinProb;
        /// <summary>戰爭市場用到哪一層：0 不用 / 1 只注資 / 2 注資＋破壞 / 3 再加包場。</summary>
        public int WarLevel;
        /// <summary>會不會投暗標急單。</summary>
        public bool UseSealed;
        /// <summary>暗標出價 = 預算 × 這個係數（暗標是「最低價得標」，所以係數愈低愈容易贏）。</summary>
        public double SealedFactor;
        /// <summary>保留現金水位（愈高愈不敢投資 → 產能愈低）。</summary>
        public int Reserve;
        /// <summary>
        /// 最多同時掛幾張單（真人的上限是 6）。這是**最有效的難度旋鈕**：
        /// 兩國的採購預算是固定的，市場上誰掛得多就吃掉多數預算，
        /// 所以「只掛 2 張」的電腦商人自然只能分到一小塊。
        /// </summary>
        public int MaxOrders;
        /// <summary>
        /// 倉庫＋鍛造中的成品上限（囤貨上限）。弱的商人不會把整條產線開滿，
        /// 這一條同時限制了「總供給量」——比調價錢更貼近「新手玩家」的樣子。
        /// </summary>
        public int MaxStock;
        /// <summary>掛單時喊到願付上限的幾成（1.0 = 喊滿；弱的商人會便宜賣）。</summary>
        public double AskMul;
        /// <summary>會不會壓制「同一個藍圖堆太多件」。</summary>
        public bool Concentration;

        public static AiKnobs Of(AiSkill s)
        {
            switch (s)
            {
                // 冠軍：冠軍挑戰賽那一套全開（含破壞合約與包場），反應 0.8 秒
                case AiSkill.Champion:
                    return new AiKnobs
                    {
                        Think = 0.8, StaleSecs = 8.0, Undercut = true, WatchUrgent = true,
                        RouteByWinner = true, FakeMax = 1, UseBonds = true, BondMinProb = 0.55,
                        WarLevel = 3, UseSealed = true, SealedFactor = 0.74, Reserve = 240,
                        MaxOrders = 6, MaxStock = 2, AskMul = 1.00, Concentration = true
                    };
                // 困難：會判斷勝方、會賣假貨、會注資，但不會破壞與包場
                case AiSkill.Hard:
                    return new AiKnobs
                    {
                        Think = 1.6, StaleSecs = 10.0, Undercut = true, WatchUrgent = true,
                        RouteByWinner = true, FakeMax = 1, UseBonds = true, BondMinProb = 0.58,
                        WarLevel = 1, UseSealed = true, SealedFactor = 0.80, Reserve = 360,
                        MaxOrders = 6, MaxStock = 2, AskMul = 0.80, Concentration = true
                    };
                // 一般：會盯急需、會讓價、會押債券、會投暗標；不賣假貨、不碰戰爭市場
                case AiSkill.Normal:
                    return new AiKnobs
                    {
                        Think = 4.0, StaleSecs = 11.0, Undercut = true, WatchUrgent = true,
                        RouteByWinner = false, FakeMax = 0, UseBonds = true, BondMinProb = 0.62,
                        WarLevel = 0, UseSealed = true, SealedFactor = 0.90, Reserve = 500,
                        MaxOrders = 6, MaxStock = 1, AskMul = 0.72, Concentration = true
                    };
                // 新手：動作慢、不盯急需、便宜賣、不押債券、不投暗標、不賣假貨
                default:
                    return new AiKnobs
                    {
                        Think = 6.0, StaleSecs = 16.0, Undercut = false, WatchUrgent = false,
                        RouteByWinner = false, FakeMax = 0, UseBonds = false, BondMinProb = 0.95,
                        WarLevel = 0, UseSealed = false, SealedFactor = 1.0, Reserve = 700,
                        MaxOrders = 6, MaxStock = 1, AskMul = 0.60, Concentration = false
                    };
            }
        }
    }

    /// <summary>一個電腦軍火商。一個席位一個實例，狀態跟著對局走（新的一局會自動重置）。</summary>
    public class DealerAi
    {
        public int Id;
        public AiSkill Skill;
        public string Name = "電腦商人";

        /// <summary>
        /// 離線調校台（_aiTune）專用：設成 true 時改用 KnobOverride 那組參數，
        /// 讓掃描程式不必每次改原始碼再重編。**正式遊玩永遠是 false。**
        /// </summary>
        public bool UseKnobOverride;
        public AiKnobs KnobOverride;

        // 預測用的觀測歷史（環狀緩衝）：戰況變化率是「誰會贏」最有力的訊號
        private const int HistCap = 16;
        private readonly double[] _histT = new double[HistCap];
        private readonly double[] _histHpDiff = new double[HistCap];
        private readonly double[] _histZ = new double[HistCap];
        private int _histCount, _histHead;

        private double _nextThink = -1;
        private double _lastT = -1;
        private double _nextSampleAt = -1;

        /// <summary>押注的勝方：-1 = 還沒看出一邊倒。</summary>
        private int _preferredWinner = -1;

        private readonly bool[] _wasBlacklisted = new bool[2];
        private double _fakePauseUntil = -1;
        private double _lastFakeAt = -99;

        private double _lastFundAt = -99;
        private double _lastSabAt = -99;
        private double _lastBidEvent = -1;

        // ---- v2.7 任務驅動（電腦商人也領 3 張卡，並照自己的能力去追）----
        private int _mFaction = -1;     // 任務要我集中餵哪一國（>= 0）
        private bool _mUrgent, _mSealed, _mFake, _mBonds, _mWar, _mBottom;

        /// <summary>每件成品上一次是掛給哪一國（暗標成交後要記帳）。</summary>
        private readonly Dictionary<int, int> _itemSide = new Dictionary<int, int>();
        /// <summary>已經算過「這件假貨賣掉了」的成品 id，避免重複累計。</summary>
        private readonly HashSet<int> _countedSoldFakes = new HashSet<int>();
        /// <summary>每件成品被撤單重掛過幾次（愈多次 → 下一輪喊愈低）。</summary>
        private readonly Dictionary<int, int> _reprice = new Dictionary<int, int>();

        public DealerAi(int id, AiSkill skill) { Id = id; Skill = skill; }

        private AiKnobs K { get { return UseKnobOverride ? KnobOverride : AiKnobs.Of(Skill); } }

        // ====================================================================
        //  主迴圈
        // ====================================================================
        /// <summary>房主每幀呼叫（內部自己節流到 Knobs.Think 一次）。</summary>
        public void Tick(MatchSim sim)
        {
            if (sim == null || !sim.Running) return;
            var p = sim.P(Id);
            if (p == null || !p.Online || p.Surrendered) return;

            // 同一個 DealerAi 實例跨局重用時，時間會倒退 → 清乾淨再打
            if (_lastT >= 0 && sim.T < _lastT - 1.0) Reset();
            _lastT = sim.T;

            if (_nextThink >= 0 && sim.T < _nextThink) return;
            _nextThink = sim.T + K.Think;

            TrackBlacklist(sim, p);
            TrackSoldFakes(p);

            int unlock = Balance.PhaseIndex(sim.CurPhase) + 1;
            double probRed = EstimateRedWin(sim);
            UpdatePreferred(sim, p, probRed);
            ReadMissions(p);

            ReviewOrders(sim, p);
            if (K.UseSealed || _mSealed) TrySealedBid(sim, p);
            ListWarehouse(sim, p);
            CraftAndBuy(sim, p, unlock, probRed);
            if (K.UseBonds || _mBonds) ManageBonds(sim, p, probRed);
            if (K.WarLevel > 0 || _mWar) ManageWarMarket(sim, p, probRed);
        }

        /// <summary>
        /// v2.7：把「自己那三張還沒達成的任務卡」翻成幾個行為旗標。
        /// 刻意只影響「餵哪一國、盯不盯急需、敢不敢賣假貨、押不押債券、投不投暗標」——
        /// 不新增任何 AI 本來不會的能力（所以各難度的強度曲線不會被任務打亂）。
        /// </summary>
        private void ReadMissions(PlayerState p)
        {
            _mFaction = -1; _mUrgent = _mSealed = _mFake = _mBonds = _mWar = _mBottom = false;
            if (!Balance.EnableMissions || !Balance.EnableMissionAi) return;
            var st = p.Missions;
            if (st.Cards == null) return;

            for (int i = 0; i < st.Cards.Length; i++)
            {
                var c = st.Cards[i];
                if (c.Done) continue;
                switch ((MissionId)c.Id)
                {
                    case MissionId.TargetFaction:
                    case MissionId.Kingmaker:
                        if (c.Target >= 0 && c.Target < 2) _mFaction = c.Target;
                        break;
                    case MissionId.UrgentEye:
                    case MissionId.Prophet:
                        _mUrgent = true; break;
                    case MissionId.SealedAce:
                    case MissionId.SealedKing:
                        _mSealed = true; break;
                    case MissionId.BlackHeart:
                    case MissionId.FakeKing:
                        _mFake = true; break;
                    case MissionId.BetRight:
                    case MissionId.HeavyBet:
                    case MissionId.BondBanker:
                        _mBonds = true; break;
                    case MissionId.BondBottom:
                        _mBonds = true; _mBottom = true; break;
                    case MissionId.Intervention:
                        _mWar = true; break;
                    case MissionId.DoubleDealer:
                        // 兩面派：要「賣得比較少的那一國」贏 → 目標是餵另一國
                        // （已經有具體的「指定一國」時以它為準，那張寫得比較明確）
                        if (_mFaction < 0 && _preferredWinner >= 0) _mFaction = 1 - _preferredWinner;
                        break;
                }
            }
        }

        private void Reset()
        {
            _nextThink = -1;
            _lastT = -1;
            _nextSampleAt = -1;
            _histCount = 0;
            _histHead = 0;
            _preferredWinner = -1;
            _wasBlacklisted[0] = _wasBlacklisted[1] = false;
            _fakePauseUntil = -1;
            _lastFakeAt = -99;
            _lastFundAt = -99;
            _lastSabAt = -99;
            _lastBidEvent = -1;
            _itemSide.Clear();
            _countedSoldFakes.Clear();
            _reprice.Clear();
        }

        // ====================================================================
        //  觀測：黑名單與假貨紀錄
        // ====================================================================
        private void TrackBlacklist(MatchSim sim, PlayerState p)
        {
            for (int f = 0; f < 2; f++)
            {
                bool bl = p.IsBlacklisted((Faction)f, sim.T);
                // 剛被黑名單 → 表示假貨被抓了。冷卻 75 秒內不要再做假貨（冠軍的做法）。
                if (bl && !_wasBlacklisted[f]) _fakePauseUntil = Math.Max(_fakePauseUntil, sim.T + 75.0);
                _wasBlacklisted[f] = bl;
            }
        }

        /// <summary>
        /// 記下「哪一件假貨賣掉了」。賣掉之後那件成品會變成 InArsenal = true，
        /// 而且 Owner 仍是自己 —— 用這兩個條件判斷，只算一次。
        /// （懷疑度本身是 PlayerState 上的真實欄位，自己讀得到，不必像挑戰賽那樣去猜。）
        /// </summary>
        private void TrackSoldFakes(PlayerState p)
        {
            for (int i = 0; i < p.Items.Count; i++)
            {
                var it = p.Items[i];
                if (it == null || !it.Fake) continue;
                bool sold = it.InArsenal || it.Owner != Id;
                if (!sold || _countedSoldFakes.Contains(it.Id)) continue;
                _countedSoldFakes.Add(it.Id);
                _itemSide.Remove(it.Id);
            }
        }

        // ====================================================================
        //  決策點 2：判斷哪一國會贏
        // ====================================================================
        private static double HpRatioOf(MatchSim sim, int f)
        {
            if (sim.HpMax == null || sim.HpMax.Length <= f || sim.HpMax[f] <= 0.0) return 1.0;
            return Balance.ClampD(sim.Hp[f] / sim.HpMax[f], 0.0, 1.0);
        }

        private void SampleWar(MatchSim sim)
        {
            if (_histCount > 0 && sim.T - _nextSampleAt < 2.0) return;
            _nextSampleAt = sim.T + 2.0;

            double hpR = HpRatioOf(sim, 0);
            double hpB = HpRatioOf(sim, 1);
            _histT[_histHead] = sim.T;
            _histHpDiff[_histHead] = hpR - hpB;
            _histZ[_histHead] = sim.Z;
            _histHead = (_histHead + 1) % HistCap;
            if (_histCount < HistCap) _histCount++;
        }

        /// <summary>紅國勝率 0..1。血差＋戰線位置＋兩者的變化率，再和債券市場價混合。</summary>
        private double EstimateRedWin(MatchSim sim)
        {
            SampleWar(sim);
            double hpDiff = HpRatioOf(sim, 0) - HpRatioOf(sim, 1);
            // Z：0 = 藍國城門（紅贏），100 = 紅國城門（藍贏）
            double zAdvRed = Balance.ClampD((50.0 - sim.Z) / 50.0, -1.0, 1.0);

            double hpTrend = 0.0, zTrend = 0.0;
            if (_histCount >= 3)
            {
                int oldest = (_histCount < HistCap) ? 0 : _histHead;
                double dt = sim.T - _histT[oldest];
                if (dt >= 4.0)
                {
                    hpTrend = (hpDiff - _histHpDiff[oldest]) / dt;
                    zTrend = (_histZ[oldest] - sim.Z) / dt;
                }
            }

            double progress = Balance.ClampD(sim.T / Balance.MatchDuration, 0.0, 1.0);
            double score = hpDiff * (3.2 + 5.2 * progress * progress)
                         + zAdvRed * (1.2 + 0.8 * progress)
                         + Balance.ClampD(hpTrend * 45.0, -1.5, 1.5)
                         + Balance.ClampD(zTrend * 0.55, -1.2, 1.2);

            // 快被破城 → 直接把天平壓過去
            if (HpRatioOf(sim, 1) < 0.16 && hpDiff > 0.14 && sim.Z < 30.0) score += 1.8;
            else if (HpRatioOf(sim, 0) < 0.16 && -hpDiff > 0.14 && sim.Z > 70.0) score -= 1.8;

            double modelProb = 1.0 / (1.0 + Math.Exp(-Balance.ClampD(score, -10.0, 10.0)));

            // 債券市場價本身就有資訊（而且它是公開的），拿來校正模型
            int bpR = sim.BondPrice(Faction.Red);
            int bpB = sim.BondPrice(Faction.Blue);
            double marketProb = (bpR + bpB > 0) ? ((double)bpR / (bpR + bpB)) : 0.5;

            return Balance.ClampD(0.65 * modelProb + 0.35 * marketProb, 0.02, 0.98);
        }

        private void UpdatePreferred(MatchSim sim, PlayerState p, double probRed)
        {
            double probBlue = 1.0 - probRed;
            int redBonds = p.Bonds[0];
            int blueBonds = p.Bonds[1];

            // 前 140 秒只認「一邊已經明顯倒」的情況，避免開局亂押
            if (sim.T < 140.0)
            {
                if (probRed >= 0.72) _preferredWinner = 0;
                else if (probBlue >= 0.72) _preferredWinner = 1;
                else _preferredWinner = -1;
                return;
            }

            // 已經押了錢在一邊 → 門檻放寬（不要一有風吹草動就翻邊）
            double redTh = (redBonds > blueBonds) ? 0.52 : 0.58;
            double blueTh = (blueBonds > redBonds) ? 0.52 : 0.58;

            if (probRed >= redTh && probRed >= probBlue) { _preferredWinner = 0; return; }
            if (probBlue >= blueTh && probBlue > probRed) { _preferredWinner = 1; return; }

            if (sim.T >= 320.0)
            {
                if (redBonds > blueBonds && probRed >= 0.48) { _preferredWinner = 0; return; }
                if (blueBonds > redBonds && probBlue >= 0.48) { _preferredWinner = 1; return; }
                _preferredWinner = (probRed >= 0.5) ? 0 : 1;
            }
        }

        // ====================================================================
        //  共用小工具
        // ====================================================================
        private bool Urgent(MatchSim sim, int bp, Faction f)
        {
            return sim.UrgentBp != null && sim.UrgentBp[(int)f] == bp;
        }

        /// <summary>該國現在願意為這個藍圖付的最高單價（急需時 +20%）。</summary>
        private int Ceiling(MatchSim sim, Blueprint bp, Faction f)
        {
            double d = sim.Distress(f);
            bool watch = K.WatchUrgent || _mUrgent;     // v2.7：任務要盯急需時也盯
            double v = (watch && Urgent(sim, bp.Id, f))
                ? Balance.UrgentCeilingPrice(bp, d)
                : Balance.CeilingPrice(bp, d);
            return v > 0 ? (int)v : 0;
        }

        /// <summary>這一國現在能不能收我的單（黑名單／被別人包場都不行）。</summary>
        private bool CanSellTo(MatchSim sim, PlayerState p, Faction f)
        {
            if (p.IsBlacklisted(f, sim.T)) return false;
            if (sim.ExclActive(f) && sim.ExclOwner[(int)f] != Id) return false;
            return true;
        }

        private int MyOrderCount(MatchSim sim)
        {
            int n = 0;
            for (int i = 0; i < sim.Orders.Count; i++) if (sim.Orders[i].Seller == Id) n++;
            return n;
        }

        private void FreeItems(MatchSim sim, PlayerState p, int blueprintId, List<Item> outList)
        {
            for (int i = 0; i < p.Items.Count; i++)
            {
                var it = p.Items[i];
                if (it.Owner != Id || it.InArsenal) continue;
                if (blueprintId >= 0 && it.BlueprintId != blueprintId) continue;
                if (sim.IsItemBusy(it.Id)) continue;
                outList.Add(it);
            }
        }

        private int MaterialCostNow(MatchSim sim, Blueprint bp, bool fake)
        {
            int iron = fake ? Half(bp.Iron) : bp.Iron;
            int powder = fake ? Half(bp.Powder) : bp.Powder;
            int mana = fake ? Half(bp.Mana) : bp.Mana;
            return iron * sim.MaterialPrice(Mat.Iron)
                 + powder * sim.MaterialPrice(Mat.Gunpowder)
                 + mana * sim.MaterialPrice(Mat.Mana);
        }

        private static int Half(int v)
        {
            if (v <= 0) return 0;
            int h = (int)Math.Ceiling(v * 0.5);
            return h < 1 ? 1 : h;
        }

        // ====================================================================
        //  決策點 4：撤掉賣不掉的單，下一次喊低一點
        // ====================================================================
        private void ReviewOrders(MatchSim sim, PlayerState p)
        {
            if (sim.Orders.Count == 0) return;
            var mine = new List<Order>();
            for (int i = 0; i < sim.Orders.Count; i++)
                if (sim.Orders[i].Seller == Id) mine.Add(sim.Orders[i]);

            for (int i = 0; i < mine.Count; i++)
            {
                if (!sim.Running) return;
                var o = mine[i];
                var bp = Blueprints.Get(o.BlueprintId);
                int ceiling = Ceiling(sim, bp, o.Target);
                double age = sim.T - o.ListedAt;
                bool cancel = false;

                // (a) 價格已經超過該國現在願意付的上限 → 永遠賣不出去
                if (o.Price > ceiling) cancel = true;
                // (b) 該國把我黑名單了，或這個國家被別人包場
                else if (!CanSellTo(sim, p, o.Target)) cancel = true;
                // (c) 上限漲上去了（變急需／戰況惡化）→ 撤單改喊高
                else if (age >= 2.0 && ceiling - o.Price >= 20 && ceiling > (int)(o.Price * 1.12)) cancel = true;
                // (d) 掛太久沒人要 → 撤單，下一輪讓價
                else if (age >= K.StaleSecs) cancel = true;

                if (!cancel) continue;
                if (sim.DoCancelOrder(Id, o.Id) != null) continue;
                if (age >= K.StaleSecs)
                {
                    int n;
                    _reprice.TryGetValue(o.ItemId, out n);
                    _reprice[o.ItemId] = Math.Min(n + 1, 6);
                }
            }
        }

        // ====================================================================
        //  決策點 3：掛單（喊到願付上限，被壓價才讓）
        // ====================================================================
        private void ListWarehouse(MatchSim sim, PlayerState p)
        {
            var free = new List<Item>();
            FreeItems(sim, p, -1, free);
            if (free.Count == 0) return;

            int cap = Math.Min(Balance.MaxOrders, K.MaxOrders);
            int active = MyOrderCount(sim);
            if (active >= cap) return;

            // 先掛「最貴 / 正在急需」的，先搶有限的格數與對方有限的預算
            free.Sort(delegate (Item a, Item b)
            {
                int sa = ListPriority(sim, a), sb = ListPriority(sim, b);
                if (sb != sa) return sb.CompareTo(sa);
                return a.Id.CompareTo(b.Id);
            });

            for (int i = 0; i < free.Count && active < cap; i++)
            {
                if (!sim.Running) return;
                var it = free[i];
                if (sim.IsItemBusy(it.Id)) continue;
                var bp = Blueprints.Get(it.BlueprintId);

                int bestF = -1, bestPrice = 0;
                double bestScore = -1.0;
                for (int f = 0; f < 2; f++)
                {
                    var fac = (Faction)f;
                    if (!CanSellTo(sim, p, fac)) continue;
                    // 假貨永遠不賣給自己押的勝方（那等於親手廢掉自己的搖錢樹）
                    if (it.Fake && _preferredWinner == f) continue;

                    int price = PriceFor(sim, it, bp, fac);
                    if (price <= 0) continue;

                    double score = price;
                    if ((K.WatchUrgent || _mUrgent) && Urgent(sim, bp.Id, fac)) score *= 1.06;
                    if (_mFaction == f) score *= 1.08;      // v2.7：任務指定要餵這一國（溫和加權）
                    if (K.RouteByWinner && _preferredWinner >= 0)
                    {
                        if (!it.Fake && _preferredWinner == f) score *= 1.22;      // 真貨餵勝方
                        else if (it.Fake && _preferredWinner != f) score *= 1.30;  // 假貨丟敗方
                    }
                    // 對手在這一國擺太多單 → 稍微避開，不要擠在同一個買家
                    score /= (1.0 + 0.05 * CompetitorOrders(sim, fac));
                    if (score > bestScore) { bestScore = score; bestF = f; bestPrice = price; }
                }

                if (bestF < 0 || bestPrice <= 0) continue;
                var target = (Faction)bestF;
                int ceil2 = Ceiling(sim, bp, target);
                int price2 = bestPrice > ceil2 ? ceil2 : bestPrice;
                if (price2 < 1) continue;

                if (sim.DoListOrder(Id, it.Id, target, price2) == null)
                {
                    active++;
                    _itemSide[it.Id] = bestF;
                }
            }
        }

        private int ListPriority(MatchSim sim, Item it)
        {
            var bp = Blueprints.Get(it.BlueprintId);
            int prio = bp.Price;
            if ((K.WatchUrgent || _mUrgent) && (Urgent(sim, bp.Id, Faction.Red) || Urgent(sim, bp.Id, Faction.Blue))) prio += 400;
            if (it.Fake) prio += 60;
            return prio;
        }

        /// <summary>這件成品賣給這一國該喊多少（1 = 喊滿上限，被壓價才往下讓）。</summary>
        private int PriceFor(MatchSim sim, Item it, Blueprint bp, Faction f)
        {
            int ceiling = Ceiling(sim, bp, f);
            if (ceiling <= 0) return 0;

            int steps;
            _reprice.TryGetValue(it.Id, out steps);
            // 弱的商人不懂行情，會比願付上限便宜賣（AskMul &lt; 1）
            int price = (K.AskMul < 1.0) ? (int)Math.Floor(ceiling * K.AskMul) : ceiling;

            if (K.Undercut)
            {
                // 被撤單重掛過 → 每次讓 6%（最多 6 次）
                for (int s = 0; s < steps && s < 6; s++) price = (int)Math.Floor(price * 0.94);

                // 買家是按「戰力／價格」排序挑單的 → 只要對手的比值比我們好，我們就賣不掉。
                // 這裡算「剛好壓過對手」的價，但不准壓到成本以下（賠錢的單不如留著）。
                double bestRival = BestRivalRatio(sim, f);
                if (bestRival > 0.0)
                {
                    double myRatio = bp.PowerMul / Math.Max(1, price);
                    if (myRatio <= bestRival)
                    {
                        int undercut = (int)Math.Floor(bp.PowerMul / bestRival) - 1;
                        int floorPrice = (int)(ceiling * 0.72);
                        int costFloor = (int)(MaterialCostNow(sim, bp, it.Fake) * 1.05);
                        if (costFloor > floorPrice) floorPrice = costFloor;
                        if (undercut < floorPrice) undercut = floorPrice;
                        if (undercut > 0 && undercut < price) price = undercut;
                    }
                }

                // 最後 40 秒：庫存不計分，倒貨換現金
                if (Balance.MatchDuration - sim.T <= 40.0)
                {
                    int clearance = (int)(ceiling * 0.90);
                    if (clearance < price) price = clearance;
                }
            }

            if (price > ceiling) price = ceiling;
            if (price < 1) price = 1;
            return price;
        }

        /// <summary>這一國市場上「戰力／價格」最好的對手比值（0 = 沒對手）。</summary>
        private double BestRivalRatio(MatchSim sim, Faction f)
        {
            double best = 0.0;
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                var o = sim.Orders[i];
                if (o.Seller == Id || o.Target != f || o.Price <= 0) continue;
                var obp = Blueprints.Get(o.BlueprintId);
                if (o.Price > Ceiling(sim, obp, f)) continue;   // 違規超價單永遠不會成交
                double r = obp.PowerMul / o.Price;
                if (r > best) best = r;
            }
            return best;
        }

        private int CompetitorOrders(MatchSim sim, Faction f)
        {
            int n = 0;
            for (int i = 0; i < sim.Orders.Count; i++)
                if (sim.Orders[i].Seller != Id && sim.Orders[i].Target == f) n++;
            return n;
        }

        // ====================================================================
        //  暗標急單（最低價得標）
        // ====================================================================
        private void TrySealedBid(MatchSim sim, PlayerState p)
        {
            var bid = sim.Bid;
            if (bid == null || !bid.Active) return;
            if (bid.EventId == _lastBidEvent) return;
            if (bid.EndTime - sim.T < 1.0) return;               // 太晚出手，來不及
            if (bid.Quantity <= 0 || bid.MaxBudget <= 0) return;
            if (p.IsBlacklisted(bid.Target, sim.T)) return;

            var bp = Blueprints.Get(bid.BlueprintId);
            if (bp == null) return;

            bool allowFake = K.FakeMax > 0
                             && !(_preferredWinner >= 0 && (int)bid.Target == _preferredWinner)
                             && FakeAllowed(sim, p, (int)bid.Target);

            // 湊貨：先找完全空的，不夠再從自己的掛單撤回來
            var picked = new List<Item>();
            var freeAll = new List<Item>();
            FreeItems(sim, p, bp.Id, freeAll);
            for (int i = 0; i < freeAll.Count && picked.Count < bid.Quantity; i++)
                if (!freeAll[i].Fake || allowFake) picked.Add(freeAll[i]);

            if (picked.Count < bid.Quantity)
            {
                var candidates = new List<Order>();
                for (int i = 0; i < sim.Orders.Count; i++)
                {
                    var o = sim.Orders[i];
                    if (o.Seller != Id || o.BlueprintId != bp.Id) continue;
                    var it = sim.FindItem(Id, o.ItemId);
                    if (it == null || (it.Fake && !allowFake)) continue;
                    candidates.Add(o);
                }
                for (int i = 0; i < candidates.Count && picked.Count < bid.Quantity; i++)
                {
                    var o = candidates[i];
                    if (sim.DoCancelOrder(Id, o.Id) != null) continue;
                    var it = sim.FindItem(Id, o.ItemId);
                    if (it == null || sim.IsItemBusy(it.Id)) continue;
                    picked.Add(it);
                }
            }
            if (picked.Count < bid.Quantity) return;

            // 出價：暗標是「最低價得標」，所以出「預算 × 係數」，但不得低於成本 × 1.12
            int cost = MaterialCostNow(sim, bp, false);
            int minProfitable = (int)Math.Ceiling((double)cost * bid.Quantity * 1.12);
            if (minProfitable >= bid.MaxBudget) return;

            int price = (int)Math.Floor(bid.MaxBudget * (K.SealedFactor - (_mSealed ? 0.08 : 0.0)));
            if (K.RouteByWinner && _preferredWinner >= 0 && (int)bid.Target == _preferredWinner) price -= 20;
            if (price < minProfitable) price = minProfitable;
            if (price < 1) price = 1;
            if (price > bid.MaxBudget) price = bid.MaxBudget;

            var ids = new int[bid.Quantity];
            for (int i = 0; i < ids.Length; i++) ids[i] = picked[i].Id;
            for (int i = 0; i < ids.Length; i++) if (sim.IsItemBusy(ids[i])) return;

            if (sim.DoSubmitSealedBid(Id, bid.EventId, ids, price) == null)
            {
                _lastBidEvent = bid.EventId;
                for (int i = 0; i < ids.Length; i++) _itemSide[ids[i]] = (int)bid.Target;
            }
        }

        // ====================================================================
        //  決策點 1／5：補鍛造槽（依每秒利潤）＋ 即時補料
        // ====================================================================
        private void CraftAndBuy(MatchSim sim, PlayerState p, int unlock, double probRed)
        {
            int guard = 0;
            while (p.Crafts.Count < p.CraftSlots && guard++ < 8)
            {
                if (!sim.Running) return;
                // 囤貨上限：弱的商人不會把整條產線開滿
                if (K.MaxStock < 90 && p.WarehouseTotal() + p.Crafts.Count >= K.MaxStock) return;

                int bestBp = -1;
                bool bestFake = false;
                double bestScore = 0.0;

                bool fakeAllowed = (K.FakeMax > 0 || _mFake)
                                   && sim.T >= _fakePauseUntil
                                   && sim.T >= 25.0
                                   && CountFakes(p) < Math.Max(1, K.FakeMax)
                                   && sim.T - _lastFakeAt >= 25.0;

                for (int b = 0; b < Blueprints.All.Length; b++)
                {
                    var bp = Blueprints.All[b];
                    if (bp.Phase > unlock) continue;

                    for (int mode = 0; mode < 2; mode++)
                    {
                        bool fake = mode == 1;
                        if (fake && !fakeAllowed) continue;

                        double craftTime = bp.CraftTime * (fake ? 0.6 : 1.0);
                        // 做完還要留時間賣掉；最後 18 秒不值得再開工
                        if (Balance.MatchDuration - sim.T < craftTime + 18.0) continue;

                        int needI = fake ? Half(bp.Iron) : bp.Iron;
                        int needP = fake ? Half(bp.Powder) : bp.Powder;
                        int needM = fake ? Half(bp.Mana) : bp.Mana;
                        int missI = Math.Max(0, needI - p.Materials[0]);
                        int missP = Math.Max(0, needP - p.Materials[1]);
                        int missM = Math.Max(0, needM - p.Materials[2]);

                        // 即時補料的成本（逐單位算，買愈多愈貴）
                        int buyCost = UnitCost(sim, Mat.Iron, missI)
                                    + UnitCost(sim, Mat.Gunpowder, missP)
                                    + UnitCost(sim, Mat.Mana, missM);
                        if (buyCost < 0) continue;                         // 市場沒那麼多貨
                        if (p.Cash < buyCost) continue;
                        if (p.Cash - buyCost < K.Reserve) continue;        // 留現金水位

                        double ownedCost = 0.90 * (
                              (needI - missI) * sim.MaterialPrice(Mat.Iron)
                            + (needP - missP) * sim.MaterialPrice(Mat.Gunpowder)
                            + (needM - missM) * sim.MaterialPrice(Mat.Mana));

                        double sale = ExpectedSale(sim, p, bp, fake, probRed);
                        if (sale <= 0.0) continue;

                        double profit = sale - (buyCost + ownedCost);
                        if (profit < 25.0) continue;

                        double score = profit / craftTime;

                        if ((K.WatchUrgent || _mUrgent) && (Urgent(sim, bp.Id, Faction.Red) || Urgent(sim, bp.Id, Faction.Blue)))
                            score *= 1.35;

                        if (K.Concentration)
                        {
                            int have = p.WarehouseCount(bp.Id) + CraftingBp(p, bp.Id);
                            if (have >= 2) score *= (have == 2) ? 0.72 : 0.45;
                        }
                        if (fake)
                        {
                            // 假貨的價值不是省料，是「賣給輸方、賺它的錢又削弱它」
                            score *= (_preferredWinner >= 0) ? 1.10 : 0.80;
                        }

                        if (score > bestScore) { bestScore = score; bestBp = b; bestFake = fake; }
                    }
                }

                if (bestBp < 0) return;
                var bb = Blueprints.Get(bestBp);
                int nM = bestFake ? Half(bb.Mana) : bb.Mana;
                int nP = bestFake ? Half(bb.Powder) : bb.Powder;
                int nI = bestFake ? Half(bb.Iron) : bb.Iron;

                if (!BuyUpTo(sim, p, Mat.Iron, nI)) return;
                if (!BuyUpTo(sim, p, Mat.Gunpowder, nP)) return;
                if (!BuyUpTo(sim, p, Mat.Mana, nM)) return;
                if (p.Crafts.Count >= p.CraftSlots) return;
                if (sim.DoStartCraft(Id, bestBp, bestFake) != null) return;
                if (bestFake) _lastFakeAt = sim.T;
            }
        }

        /// <summary>把某種原料補到至少 need 個（逐單位買，遇到沒錢／沒貨就停）。</summary>
        private bool BuyUpTo(MatchSim sim, PlayerState p, Mat m, int need)
        {
            int idx = (int)m;
            int guard = 0;
            while (p.Materials[idx] < need && guard++ < 20)
            {
                if (!sim.Running || sim.MatStock[idx] < 1) return false;
                int price = sim.MaterialPrice(m);
                if (price <= 0) return false;
                if (p.Cash - price < K.Reserve) return p.Materials[idx] >= need;
                if (sim.DoBuyMaterial(Id, m, 1, false) != null) return p.Materials[idx] >= need;
            }
            return p.Materials[idx] >= need;
        }

        /// <summary>買 n 個要多少錢（-1 = 市場庫存不夠）。</summary>
        private int UnitCost(MatchSim sim, Mat m, int n)
        {
            if (n <= 0) return 0;
            int idx = (int)m;
            if (sim.MatStock[idx] < n) return -1;
            int stock = sim.MatStock[idx];
            int total = 0;
            for (int i = 0; i < n; i++)
            {
                int price = sim.MaterialPrice(m, stock - i);
                if (price < 0) return -1;
                total += price;
            }
            return total;
        }

        /// <summary>這件東西大概能賣多少（取兩國裡比較好的一邊，再依市場競爭打個折）。</summary>
        private double ExpectedSale(MatchSim sim, PlayerState p, Blueprint bp, bool fake, double probRed)
        {
            double best = 0.0;
            for (int f = 0; f < 2; f++)
            {
                var fac = (Faction)f;
                if (!CanSellTo(sim, p, fac)) continue;
                if (fake)
                {
                    if (_preferredWinner == f) continue;                 // 不毒自己的勝方
                    if (!FakeAllowed(sim, p, f)) continue;
                }
                double distress = sim.Distress(fac);
                bool stillUrgent = (K.WatchUrgent || _mUrgent) && Urgent(sim, bp.Id, fac)
                                   && sim.UrgentTimer[f] >= bp.CraftTime + 5.0;
                int ceiling = stillUrgent
                    ? Balance.UrgentCeilingPrice(bp, distress)
                    : Balance.CeilingPrice(bp, distress);

                double v = ceiling * 0.93;   // 市場上有別人搶單，打個折比較誠實
                if (!fake && K.RouteByWinner && _preferredWinner == f) v *= 1.08;
                if (!fake && _mFaction == f) v *= 1.03;      // v2.7 任務指定的那一國
                if (v > best) best = v;
            }
            return best;
        }

        private int CountFakes(PlayerState p)
        {
            int n = 0;
            for (int i = 0; i < p.Crafts.Count; i++) if (p.Crafts[i].Fake) n++;
            for (int i = 0; i < p.Items.Count; i++)
            {
                var it = p.Items[i];
                if (it.Fake && it.Owner == Id && !it.InArsenal) n++;
            }
            return n;
        }

        private int CraftingBp(PlayerState p, int bpId)
        {
            int n = 0;
            for (int i = 0; i < p.Crafts.Count; i++) if (p.Crafts[i].BlueprintId == bpId) n++;
            return n;
        }

        /// <summary>
        /// 假貨能不能賣給這一國。懷疑度是真實欄位（自己的狀態），所以直接讀，
        /// 不用像挑戰賽那樣去猜。炸一次 +35、滿 100 就被黑名單 45 秒。
        /// </summary>
        private bool FakeAllowed(MatchSim sim, PlayerState p, int f)
        {
            if (sim.T < _fakePauseUntil) return false;
            if (p.IsBlacklisted((Faction)f, sim.T)) return false;
            float s = p.Suspicion[f];
            float other = p.Suspicion[1 - f];
            return s + Balance.SuspicionPerBackfire <= 75f && other < 60f;
        }

        // ====================================================================
        //  決策點 7a：債券
        // ====================================================================
        private void ManageBonds(MatchSim sim, PlayerState p, double probRed)
        {
            double probBlue = 1.0 - probRed;

            // 認賠：戰況明顯翻盤才砍（不要一有波動就砍，砍在手續費上）
            for (int f = 0; f < 2; f++)
            {
                int held = p.Bonds[f];
                if (held <= 0) continue;
                double probF = (f == 0) ? probRed : probBlue;
                if (sim.T < 200.0 || probF >= 0.28) continue;
                int sell = sim.BondSellPrice((Faction)f);
                if (sell > probF * Balance.BondPayout + 85.0) sim.DoSellBond(Id, (Faction)f, held);
            }

            int target = _preferredWinner;
            if (target < 0) target = (probRed >= 0.5) ? 0 : 1;
            double prob = (target == 0) ? probRed : probBlue;

            // v2.7「抄底」任務：便宜（≤350）就買，不管勝率——那張卡要的正是逆勢進場
            if (_mBottom)
            {
                for (int f = 0; f < 2; f++)
                {
                    if (sim.BondPrice((Faction)f) > Balance.MissionCheapBondPrice) continue;
                    int guardB = 0;
                    while (guardB++ < 8)
                    {
                        if (p.Bonds[f] >= p.BondCap(f)) break;
                        int pr = sim.BondPrice((Faction)f);
                        if (pr > Balance.MissionCheapBondPrice) break;
                        if (p.Cash - pr < K.Reserve) break;
                        if (sim.DoBuyBond(Id, (Faction)f, 1) != null) break;
                    }
                }
            }

            double minProb = K.BondMinProb - (_mBonds ? 0.08 : 0.0);
            if (prob < minProb) return;

            var fac = (Faction)target;
            double reserve = K.Reserve + p.CraftSlots * 110.0;
            if (Balance.MatchDuration - sim.T <= 45.0) reserve = 0.0;   // 最後衝刺：現金沒有利息

            int guard = 0;
            while (guard++ < 25)
            {
                if (!sim.Running) return;
                if (p.Bonds[target] >= p.BondCap(target)) return;
                int price = sim.BondPrice(fac);
                if (price <= 0) return;
                double ev = prob * Balance.BondPayout - price;
                if (ev < 60.0) return;
                if (p.Cash - price < reserve) return;
                if (sim.DoBuyBond(Id, fac, 1) != null) return;
            }
        }

        // ====================================================================
        //  決策點 7b：戰爭市場（注資／破壞／包場）
        // ====================================================================
        private void ManageWarMarket(MatchSim sim, PlayerState p, double probRed)
        {
            if (sim.WarMarketLocked) return;
            if (_preferredWinner < 0) return;

            int winner = _preferredWinner;
            int loser = 1 - winner;
            var winFac = (Faction)winner;
            var loseFac = (Faction)loser;
            double winProb = (winner == 0) ? probRed : 1.0 - probRed;

            // 只有「真的押了錢在一邊」才值得再花錢去影響戰局
            if (p.Bonds[winner] < 2) return;
            if (winProb > 0.90) return;      // 已經穩贏，不用再花錢

            double cashFloor = 260.0 + p.CraftSlots * 80.0;

            // A. 注資自己押的那一國（個人冷卻 20 秒）
            if (sim.T - _lastFundAt >= 20.5)
            {
                double winnerHp = HpRatioOf(sim, winner);
                bool pressured = winnerHp < 0.62
                              || (winner == 0 && sim.Z > 56.0)
                              || (winner == 1 && sim.Z < 44.0);
                int[] order = pressured
                    ? new int[] { Balance.FundItemFortify, Balance.FundItemLevy, Balance.FundItemMorale }
                    : new int[] { Balance.FundItemMorale, Balance.FundItemLevy, Balance.FundItemFortify };

                for (int i = 0; i < order.Length; i++)
                {
                    int item = order[i];
                    if (sim.FundActive(winFac, item)) continue;
                    int cost = sim.FundCostFor(winFac, item);
                    if (cost <= 0) continue;
                    if (cost > p.Bonds[winner] * Balance.BondPayout * 0.16) break;   // 別為了一張券砸鍋
                    if (p.Cash - cost < cashFloor) break;
                    if (sim.DoFundWar(Id, winFac, item) == null) _lastFundAt = sim.T;
                    break;
                }
            }

            // B. 破壞對手那一國（個人冷卻 35 秒）— 困難以上才做
            if (K.WarLevel >= 2 && sim.T - _lastSabAt >= 35.5 && p.Bonds[winner] >= 3)
            {
                int item = -1;
                if (!sim.WSabActive(loseFac, Balance.WSabItemCutSupply)) item = Balance.WSabItemCutSupply;
                else if (!sim.WSabActive(loseFac, Balance.WSabItemBribeGuard)) item = Balance.WSabItemBribeGuard;
                if (item >= 0)
                {
                    int cost = Balance.WSabCost(item);
                    if (p.Cash - cost >= cashFloor)
                        if (sim.DoWarSabotage(Id, item, loseFac) == null) _lastSabAt = sim.T;
                }
            }

            // C. 包場自己押的那一國 — 只有冠軍才玩，而且現金要很厚
            if (K.WarLevel >= 3 && p.Cash >= 2000)
            {
                var auc = sim.AuctionOf(winFac);
                if (auc != null && sim.MyExclBid(Id, winFac) == 0)
                {
                    if (p.Bonds[winner] >= 2 && winProb >= 0.45)
                        sim.DoBidExclusive(Id, winFac, Balance.ExclBasePrice + 60);
                }
            }
        }
    }
}
