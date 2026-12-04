// ============================================================================
//  Runner.cs — 八家 AI 挑戰賽的評分跑道
//
//  用法（由 RunSubmission.ps1 呼叫，不直接跑）：
//      dotnet run -c Release --project _experiments\build\<代號>
//
//  它做的事（完全對應 _experiments/rubric_v1.md）：
//    S0  4 個標準 Bot          × 種子 1–10   → 基準線
//    S1  座位0 = 參賽者 + 3 標準 Bot × 種子 1–10 → 主指標（財富比）
//    S2  4 個座位全部 = 參賽者  × 種子 1–10   → 一致性／卡死／靜態污染
//    決定性  S1/種子1 跑兩次，逐位比對（rubric §4 D1 最硬的一條）
//
//  它**不修改**參賽程式碼、也不幫它補東西。編不過就是編不過（由 .ps1 記錄）。
//
//  ⚠️ 呼叫節奏：題目向參賽者承諾「每 0.2 秒呼叫一次 Tick」，
//     所以參賽者一律每 0.2 秒（= 4 個模擬步）呼叫一次，
//     而標準 Bot 照 _harness 的作法每 0.05 秒呼叫（它自己內部有 0.2 秒節流）。
//     這樣兩邊的決策頻率一致，不會偷給參賽者 4 倍的出手機會。
// ============================================================================
using System;
using System.Collections.Generic;
using System.Text;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    internal interface IBrain
    {
        void Tick(MatchSim sim, int me);
        bool IsContestant { get; }
    }

    /// <summary>
    /// 對照組：凍結的標準 Bot。
    /// ⚠️ 為什麼不是「10 個種子」而是「10 個環境」：MatchSim 的 seed 只餵給 _rng，
    ///    而 _rng 只在假貨炸膛／暗算／炸軍械庫／暗標時才被消費。沒有人用假貨的對局，
    ///    10 個種子會跑出**逐位相同**的同一場（實測 min==median==2.212 就是這樣被抓到的）。
    ///    所以要製造變異只能換對手的打法（沿用 _harness 的作法：它用 WarOffset／LookPhase）。
    /// </summary>
    internal sealed class Env
    {
        public string name;
        public string[] opp = new string[3];     // 座位 1/2/3 的標準 Bot 模式
        public bool[] fake = new bool[3];        // 逐座位：這一隻賣假貨
        public bool[] war = new bool[3];         // 逐座位：這一隻用戰爭市場
        public Env(string name, string a, string b, string c)
        {
            this.name = name;
            opp[0] = a; opp[1] = b; opp[2] = c;
        }
        public Env Fake(int i) { fake[i] = true; return this; }
        public Env War(int i) { war[i] = true; return this; }
        public Env FakeAll() { fake[0] = fake[1] = fake[2] = true; return this; }
        public Env WarAll() { war[0] = war[1] = war[2] = true; return this; }
    }

    internal sealed class StdBrain : IBrain
    {
        private readonly Bot _b;
        public StdBrain(Bot b) { _b = b; }
        public bool IsContestant { get { return false; } }
        public void Tick(MatchSim sim, int me) { _b.Tick(sim); }
    }

    /// <summary>參賽者：八家之一的提交。</summary>
    internal sealed class AiBrain : IBrain
    {
        private readonly DealerAi _ai = new DealerAi();
        public bool IsContestant { get { return true; } }
        public void Tick(MatchSim sim, int me) { _ai.Tick(sim, me); }
    }

    internal sealed class RunStats
    {
        public int env;             // 環境編號 0..9
        public int mode;            // 0=S0 對照 / 1=S1 主情境 / 2=S2 四胞胎
        public double endT;
        public int winner;
        public long wealth;         // 座位 0（S1/S2 就是參賽者）
        public double othersAvg;
        public double ratio;
        public long totalWealthAll;
        public int sales;
        public long revenue;
        public int ordersPosted;
        public int overCeiling;
        public int cancels;
        public int relists;
        public int crafts;
        public int buys;            // 成功買料次數（靠 p.Materials 遞增偵測；sim 不記拒絕，只能量這個）
        public int craftsLate;      // 第三階段（t>=300）才完成的鍛造
        public int craftsLateTop;   // 其中是第三階段藍圖或當期急需的
        public int distinctBps;
        public bool fakeUsed;
        public bool bondUsed;
        public bool warUsed;
        public double inert;
        public int exceptions;
        public string firstException;
        public bool runaway;        // 單場超過 60 秒牆鐘（八成是無窮迴圈）
    }

    internal sealed class MineOrder
    {
        public int itemId;
        public Item item;
        public double lastSeenT;
    }

    internal static class Runner
    {
        private const double Dt = 0.05;
        private const double MaxT = 700.0;
        private const double ContestantPeriod = 0.2;
        private const int Seats = 4;

        /// <summary>
        /// 10 個環境（rubric v1.1 §6）。全部只由「凍結的標準 Bot」組成，
        /// 參賽者在每一個環境裡都面對同樣的三個對手，所以 10 個數字可以互相比較。
        /// </summary>
        private static readonly Env[] Envs = BuildEnvs();

        private static Env[] BuildEnvs()
        {
            var l = new List<Env>();
            l.Add(new Env("E1 全員盲賣", "weaker", "weaker", "weaker"));
            l.Add(new Env("E2 一個追單型", "hunter", "weaker", "weaker"));
            l.Add(new Env("E3 兩個追單型", "hunter", "hunter", "weaker"));
            l.Add(new Env("E4 全員只賣紅國", "red", "red", "red"));
            // ⚠️ 原本的 E5「全員只賣藍國」被換掉了：紅藍在這局是對稱的，
            //    實測 E5 與 E4 的營收/時長/成交數**每一位都相同**，等於同一個環境跑兩次。
            l.Add(new Env("E5 追單＋忠誠混編", "hunter", "red", "blue"));
            l.Add(new Env("E6 忠誠賣家 2v1", "red", "red", "blue"));
            l.Add(new Env("E7 全員賣假貨", "weaker", "weaker", "weaker").FakeAll());
            l.Add(new Env("E8 全員用戰爭市場", "weaker", "weaker", "weaker").WarAll());
            l.Add(new Env("E9 追單＋假貨＋盲賣", "hunter", "weaker", "weaker").Fake(1));
            l.Add(new Env("E10 假貨＋戰爭市場", "weaker", "weaker", "weaker").FakeAll().WarAll());
            return l.ToArray();
        }

        /// <summary>建立這個環境裡的標準 Bot。seat0=true 時座位 0 固定 weaker 且不吃假貨/戰爭市場旗標（S0 對照組用）。</summary>
        private static Bot MakeStd(int id, Env e, int oppIndex, bool seat0)
        {
            Bot b = seat0 ? new Bot(id, "weaker") : new Bot(id, e.opp[oppIndex]);
            if (!seat0)
            {
                if (e.fake[oppIndex]) b.Fake = true;
                if (e.war[oppIndex]) b.WarMarket = true;
            }
            return b;
        }

        private static RunStats RunOne(int envIndex, int mode)
        {
            Env env = Envs[envIndex];
            // seed 仍然給 envIndex+1：萬一這局真的用到 _rng（假貨/暗算/暗標），
            // 也讓不同環境的亂數序列不同；沒用到時它自然不影響結果。
            var sim = new MatchSim(Seats, envIndex + 1);
            var brains = new IBrain[Seats];
            for (int i = 0; i < Seats; i++)
            {
                bool contestant = (mode == 2) || (mode == 1 && i == 0);
                if (contestant) brains[i] = new AiBrain();
                else if (i == 0) brains[i] = new StdBrain(MakeStd(0, env, 0, true));
                else brains[i] = new StdBrain(MakeStd(i, env, i - 1, false));
            }

            var r = new RunStats();
            r.env = envIndex;
            r.mode = mode;

            double nextContestant = 0;
            var mine = new Dictionary<int, MineOrder>();
            var cancelledItems = new HashSet<int>();
            var bps = new HashSet<int>();
            PlayerState p0 = sim.P(0);
            // 買料偵測：MatchSim 只有 DoBuyMaterial 會讓 Materials 變多（鍛造只會變少），
            // 所以「Materials 任一格變大」= 一次成功的買料。這是 rubric §5 決策點 1 的行為證據。
            int[] prevMat = new int[3];
            if (p0 != null) { prevMat[0] = p0.Materials[0]; prevMat[1] = p0.Materials[1]; prevMat[2] = p0.Materials[2]; }
            // 牆鐘保護：參賽者被禁止用時間 API，但**跑道**可以。
            // 若某份提交寫出無窮迴圈（while(true) 之類），沒有這個守衛整個實驗會卡死。
            int wallStart = Environment.TickCount;

            while (sim.Running && sim.T < MaxT)
            {
                if (Environment.TickCount - wallStart > 60000)
                {
                    r.runaway = true;
                    r.exceptions++;
                    if (r.firstException == null) r.firstException = "runaway: 單場超過 60 秒牆鐘（疑似無窮迴圈）";
                    break;
                }
                // ---- 1) 決策 ----
                for (int id = 0; id < Seats; id++)
                {
                    if (brains[id].IsContestant && sim.T + 1e-9 < nextContestant) continue;
                    try { brains[id].Tick(sim, id); }
                    catch (Exception ex)
                    {
                        r.exceptions++;
                        if (r.firstException == null)
                            r.firstException = ex.GetType().Name + ": " + ex.Message;
                    }
                    if (brains[id].IsContestant) nextContestant = sim.T + ContestantPeriod;
                }

                // ---- 2) 推進 ----
                sim.Update(Dt);

                // ---- 3) 事件（成交／鍛造完成都由模擬層推播，比對狀態更可靠）----
                List<SimEvent> evs = sim.DrainEvents();
                for (int i = 0; i < evs.Count; i++)
                {
                    SimEvent e = evs[i];
                    if (e.Kind == "sale" && e.A == 0) { r.sales++; r.revenue += e.C; }
                    else if (e.Kind == "craft" && e.A == 0)
                    {
                        r.crafts++;
                        bps.Add(e.B);
                        if (e.C == 1) r.fakeUsed = true;
                        bool late = sim.T >= 300.0;
                        bool top = (e.B >= 4) || sim.UrgentBp[0] == e.B || sim.UrgentBp[1] == e.B;
                        if (late)
                        {
                            r.craftsLate++;
                            if (top) r.craftsLateTop++;
                        }
                    }
                }

                // ---- 4) 掛單帳本（新增 / 消失 / 撤單後重掛 / 掛高於願付上限）----
                var now = new Dictionary<int, Order>();
                for (int i = 0; i < sim.Orders.Count; i++)
                {
                    Order o = sim.Orders[i];
                    if (o.Seller == 0) now[o.Id] = o;
                }
                foreach (KeyValuePair<int, Order> kv in now)
                {
                    if (!mine.ContainsKey(kv.Key))
                    {
                        Order o = kv.Value;
                        Blueprint bp = Blueprints.Get(o.BlueprintId);
                        double mul = Balance.PayCeilingMul(sim.Distress(o.Target));
                        if (sim.UrgentBp[(int)o.Target] == o.BlueprintId) mul *= Balance.UrgentPriceBonus;
                        int ceil = (int)Math.Floor(bp.Price * mul);
                        r.ordersPosted++;
                        if (o.Price > ceil) r.overCeiling++;
                        if (cancelledItems.Contains(o.ItemId)) r.relists++;
                        var mo = new MineOrder();
                        mo.itemId = o.ItemId;
                        mo.item = sim.FindItem(0, o.ItemId);
                        mo.lastSeenT = sim.T;
                        mine[kv.Key] = mo;
                    }
                    else mine[kv.Key].lastSeenT = sim.T;
                }
                var gone = new List<int>();
                foreach (KeyValuePair<int, MineOrder> kv in mine)
                    if (!now.ContainsKey(kv.Key)) gone.Add(kv.Key);
                for (int i = 0; i < gone.Count; i++)
                {
                    MineOrder mo = mine[gone[i]];
                    bool sold = mo.item != null && mo.item.InArsenal;
                    if (!sold) { r.cancels++; cancelledItems.Add(mo.itemId); }
                    mine.Remove(gone[i]);
                }

                // ---- 5) 狀態取樣 ----
                if (p0 != null)
                {
                    bool bought = false;
                    for (int m = 0; m < 3; m++)
                    {
                        if (p0.Materials[m] > prevMat[m]) bought = true;
                        prevMat[m] = p0.Materials[m];
                    }
                    if (bought) r.buys++;
                    if (p0.Bonds[0] + p0.Bonds[1] > 0) r.bondUsed = true;
                    bool busyCraft = p0.Crafts.Count > 0;
                    bool sellable = false;
                    for (int i = 0; i < p0.Items.Count; i++)
                    {
                        Item it = p0.Items[i];
                        if (it.Owner == 0 && !it.InArsenal && !sim.IsItemBusy(it.Id)) { sellable = true; break; }
                    }
                    if (!busyCraft && !sellable && mine.Count == 0) r.inert += Dt;
                }
                for (int k = 0; k < 6; k++)
                    if (sim.FundLeft[k] > sim.T || sim.WSabLeft[k] > sim.T) r.warUsed = true;
                if (sim.ExclOwner[0] >= 0 || sim.ExclOwner[1] >= 0) r.warUsed = true;
            }

            // ---- 收尾 ----
            r.endT = sim.T;
            r.winner = sim.WinnerFaction;
            r.wealth = sim.WealthOf(0);
            long sum = 0; int n = 0; long tot = 0;
            for (int i = 0; i < Seats; i++)
            {
                long w = sim.WealthOf(i);
                tot += w;
                if (i > 0) { sum += w; n++; }
            }
            r.othersAvg = n > 0 ? (double)sum / n : 0;
            r.ratio = r.othersAvg > 0 ? r.wealth / r.othersAvg : 0;
            r.totalWealthAll = tot;
            r.distinctBps = bps.Count;
            return r;
        }

        // ---- 極簡 JSON 輸出（不引入任何序列化相依）----
        private static void J(StringBuilder sb, string k, double v) { sb.Append('"').Append(k).Append("\":").Append(v.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)); }
        private static void J(StringBuilder sb, string k, long v) { sb.Append('"').Append(k).Append("\":").Append(v); }
        private static void J(StringBuilder sb, string k, int v) { sb.Append('"').Append(k).Append("\":").Append(v); }
        private static void J(StringBuilder sb, string k, bool v) { sb.Append('"').Append(k).Append("\":").Append(v ? "true" : "false"); }
        private static void J(StringBuilder sb, string k, string v)
        {
            sb.Append('"').Append(k).Append("\":");
            if (v == null) sb.Append("null");
            else
            {
                sb.Append('"');
                for (int i = 0; i < v.Length; i++)
                {
                    char c = v[i];
                    if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                    else if (c < ' ') sb.Append(' ');
                    else sb.Append(c);
                }
                sb.Append('"');
            }
        }

        private static void AppendRun(StringBuilder sb, RunStats r)
        {
            sb.Append('{');
            J(sb, "env", r.env); sb.Append(',');
            J(sb, "endT", r.endT); sb.Append(',');
            J(sb, "winner", r.winner); sb.Append(',');
            J(sb, "wealth", r.wealth); sb.Append(',');
            J(sb, "othersAvg", r.othersAvg); sb.Append(',');
            J(sb, "ratio", r.ratio); sb.Append(',');
            J(sb, "sales", r.sales); sb.Append(',');
            J(sb, "revenue", r.revenue); sb.Append(',');
            J(sb, "ordersPosted", r.ordersPosted); sb.Append(',');
            J(sb, "overCeiling", r.overCeiling); sb.Append(',');
            J(sb, "cancels", r.cancels); sb.Append(',');
            J(sb, "relists", r.relists); sb.Append(',');
            J(sb, "crafts", r.crafts); sb.Append(',');
            J(sb, "buys", r.buys); sb.Append(',');
            J(sb, "craftsLate", r.craftsLate); sb.Append(',');
            J(sb, "craftsLateTop", r.craftsLateTop); sb.Append(',');
            J(sb, "distinctBps", r.distinctBps); sb.Append(',');
            J(sb, "fakeUsed", r.fakeUsed); sb.Append(',');
            J(sb, "bondUsed", r.bondUsed); sb.Append(',');
            J(sb, "warUsed", r.warUsed); sb.Append(',');
            J(sb, "inert", r.inert); sb.Append(',');
            J(sb, "exceptions", r.exceptions); sb.Append(',');
            J(sb, "runaway", r.runaway); sb.Append(',');
            J(sb, "firstException", r.firstException);
            sb.Append('}');
        }

        private static double Median(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            var c = new List<double>(xs);
            c.Sort();
            int n = c.Count;
            return (n % 2 == 1) ? c[n / 2] : (c[n / 2 - 1] + c[n / 2]) / 2.0;
        }

        private static double Min(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            double m = xs[0];
            for (int i = 1; i < xs.Count; i++) if (xs[i] < m) m = xs[i];
            return m;
        }

        // 注意：這個方法刻意**不叫 Main** —— 叫 Main 會和下面的 Program.Main
        // 一起變成兩個入口點（CS0017），編譯會直接失敗。
        public static int RunAll(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            var sb = new StringBuilder();
            int nEnv = Envs.Length;

            // ---- 決定性（rubric §4 D1）：同一環境跑兩次，必須逐位相同 ----
            RunStats d1 = RunOne(0, 1);
            RunStats d2 = RunOne(0, 1);
            bool det = d1.endT.Equals(d2.endT) && d1.winner == d2.winner && d1.wealth == d2.wealth
                       && d1.sales == d2.sales && d1.revenue == d2.revenue && d1.crafts == d2.crafts
                       && d1.ordersPosted == d2.ordersPosted;

            var s0 = new List<RunStats>();
            var s1 = new List<RunStats>();
            var s2 = new List<RunStats>();
            for (int i = 0; i < nEnv; i++) s0.Add(RunOne(i, 0));
            for (int i = 0; i < nEnv; i++) s1.Add(RunOne(i, 1));
            for (int i = 0; i < nEnv; i++) s2.Add(RunOne(i, 2));

            var r1 = new List<double>();
            var w1 = new List<double>();   // 主指標：絕對財富（中位數）
            var r2 = new List<double>();
            int totExc = 0; string firstExc = null; bool anyRunaway = false;
            int totOver = 0; int totOrders = 0; int totCancels = 0; int totRelists = 0;
            int totBuys = 0; int totSales = 0; double inertWorst = 0;
            int late = 0; int lateTop = 0; int minBps = 99;
            bool fake = false, bond = false, war = false;
            double medInert = 0;
            var inertList = new List<double>();
            var lenList = new List<double>();

            for (int i = 0; i < s1.Count; i++)
            {
                RunStats r = s1[i];
                r1.Add(r.ratio);
                w1.Add((double)r.wealth);
                totExc += r.exceptions;
                if (r.runaway) anyRunaway = true;
                if (firstExc == null && r.firstException != null) firstExc = r.firstException;
                totOver += r.overCeiling; totOrders += r.ordersPosted;
                totCancels += r.cancels; totRelists += r.relists;
                totBuys += r.buys; totSales += r.sales;
                if (r.endT > 0 && r.inert / r.endT > inertWorst) inertWorst = r.inert / r.endT;
                late += r.craftsLate; lateTop += r.craftsLateTop;
                if (r.distinctBps < minBps) minBps = r.distinctBps;
                fake |= r.fakeUsed; bond |= r.bondUsed; war |= r.warUsed;
                inertList.Add(r.inert);
                lenList.Add(r.endT);
            }
            for (int i = 0; i < s2.Count; i++)
            {
                r2.Add(s2[i].ratio);
                totExc += s2[i].exceptions;
                if (s2[i].runaway) anyRunaway = true;
                if (firstExc == null && s2[i].firstException != null) firstExc = s2[i].firstException;
            }
            medInert = Median(inertList);

            sb.Append('{');
            sb.Append("\"envNames\":[");
            for (int i = 0; i < nEnv; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(Envs[i].name).Append('"');
            }
            sb.Append("],");
            J(sb, "determinism", det); sb.Append(',');
            // 主指標（rubric v1.1）：10 個環境的「參賽者絕對財富中位數」。
            // 不用財富比排行——因為在「全員只賣紅國」「全員賣假貨」這種環境裡，
            // 對手的財富會塌到接近 0，比值被除以很小的數而爆掉（實測 47.98 / 17.28）。
            J(sb, "s1_wealthMed", Median(w1)); sb.Append(',');
            J(sb, "s1_wealthSum", Sum(w1)); sb.Append(',');
            J(sb, "s1_wealthMin", Min(w1)); sb.Append(',');
            J(sb, "s1_ratioMed", Median(r1)); sb.Append(',');
            J(sb, "s1_ratioMin", Min(r1)); sb.Append(',');
            J(sb, "s1_lenMin", Min(lenList)); sb.Append(',');
            J(sb, "s1_lenMax", Max(lenList)); sb.Append(',');
            J(sb, "s1_inertMed", medInert); sb.Append(',');
            J(sb, "s2_ratioMed", Median(r2)); sb.Append(',');
            J(sb, "exceptions", totExc); sb.Append(',');
            J(sb, "runaway", anyRunaway); sb.Append(',');
            J(sb, "firstException", firstExc); sb.Append(',');
            J(sb, "overCeilingRatio", totOrders > 0 ? (double)totOver / totOrders : 0.0); sb.Append(',');
            J(sb, "ordersPosted", totOrders); sb.Append(',');
            J(sb, "sales", totSales); sb.Append(',');
            J(sb, "buys", totBuys); sb.Append(',');
            J(sb, "s1_inertWorst", inertWorst); sb.Append(',');
            J(sb, "cancels", totCancels); sb.Append(',');
            J(sb, "relists", totRelists); sb.Append(',');
            J(sb, "craftsLate", late); sb.Append(',');
            J(sb, "craftsLateTop", lateTop); sb.Append(',');
            J(sb, "minDistinctBps", minBps == 99 ? 0 : minBps); sb.Append(',');
            J(sb, "fakeUsed", fake); sb.Append(',');
            J(sb, "bondUsed", bond); sb.Append(',');
            J(sb, "warUsed", war); sb.Append(',');

            sb.Append("\"s1\":[");
            for (int i = 0; i < s1.Count; i++) { if (i > 0) sb.Append(','); AppendRun(sb, s1[i]); }
            sb.Append("],\"s2\":[");
            for (int i = 0; i < s2.Count; i++) { if (i > 0) sb.Append(','); AppendRun(sb, s2[i]); }
            sb.Append("],\"s0\":[");
            for (int i = 0; i < s0.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('{');
                J(sb, "env", s0[i].env); sb.Append(',');
                J(sb, "endT", s0[i].endT); sb.Append(',');
                J(sb, "totalWealthAll", s0[i].totalWealthAll); sb.Append(',');
                J(sb, "sales", s0[i].sales);
                sb.Append('}');
            }
            sb.Append(']');
            sb.Append('}');

            Console.WriteLine(sb.ToString());
            return 0;
        }

        private static double Max(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            double m = xs[0];
            for (int i = 1; i < xs.Count; i++) if (xs[i] > m) m = xs[i];
            return m;
        }

        private static double Sum(List<double> xs)
        {
            double s = 0;
            for (int i = 0; i < xs.Count; i++) s += xs[i];
            return s;
        }
    }

    public static class Program
    {
        public static int Main(string[] args) { return Runner.RunAll(args); }
    }
}
