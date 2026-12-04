// ============================================================================
//  _aiTune/Program.cs — 「遊戲內建 AI 商人」的離線調校台
//
//  為什麼要有這個檔案：
//    八家挑戰賽的冠軍（Gemini）在跑道上的財富是標準 Bot 的 14.3 倍。
//    本專案的難度紅線是 0.7～1.5 倍 —— 直接把冠軍塞進遊戲，家人永遠贏不了。
//    所以遊戲內建 AI 重寫成四段難度，這支程式負責量出每一段到底是幾倍。
//
//  跑道刻意和 _experiments 完全相同（同樣 10 個環境、同樣 dt=0.05、
//  同樣的凍結標準 Bot），所以量出來的數字可以和八家挑戰賽的成績直接比較。
//
//  用法：
//    dotnet run -c Release --project _aiTune
//    dotnet run -c Release --project _aiTune -- --detail Hard
// ============================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Profiteer.Experiment;   // StdBot（八家挑戰賽凍結的對照組）
using Profiteer.Sim;

namespace Profiteer.AiTune
{
    internal sealed class Env
    {
        public string Name;
        public string[] Opp = new string[3];     // 座位 1/2/3 的標準 Bot 模式
        public bool[] Fake = new bool[3];
        public bool[] War = new bool[3];
        public Env(string name, string a, string b, string c)
        {
            Name = name; Opp[0] = a; Opp[1] = b; Opp[2] = c;
        }
        public Env F(int i) { Fake[i] = true; return this; }
        public Env W(int i) { War[i] = true; return this; }
        public Env FakeAll() { Fake[0] = Fake[1] = Fake[2] = true; return this; }
        public Env WarAll() { War[0] = War[1] = War[2] = true; return this; }
    }

    internal sealed class Res
    {
        public int Env;
        public double EndT;
        public int Winner;
        public long Wealth;
        public double OthersAvg;
        public double Ratio;
        public int Sales;
        public long Revenue;      // 成交總額（賣出去的錢，不是最後現金）
        public long OthersCash;   // 三家對手最後現金合計
        public int OthersSales;
        public int Stock;         // 結束時倉庫還剩幾件
        public int Bonds;
        public int Orders;
        public int OverCeiling;
        public int Crafts;
        public int Cancels;
        public bool FakeUsed;
        public bool BondUsed;
        public bool WarUsed;
        public int Exceptions;
        public string FirstException;
    }

    internal static class Program
    {
        private const double Dt = 0.05;
        private const double MaxT = 700.0;
        private const double AiPeriod = 0.2;     // 和挑戰賽給參賽者的節奏一致
        private const int Seats = 4;

        private static readonly Env[] Envs =
        {
            new Env("E1 全員盲賣",       "weaker", "weaker", "weaker"),
            new Env("E2 一個追單型",     "hunter", "weaker", "weaker"),
            new Env("E3 兩個追單型",     "hunter", "hunter", "weaker"),
            new Env("E4 全員只賣紅國",   "red",    "red",    "red"),
            new Env("E5 追單＋忠誠混編", "hunter", "red",    "blue"),
            new Env("E6 忠誠賣家 2v1",   "red",    "red",    "blue"),
            new Env("E7 全員賣假貨",     "weaker", "weaker", "weaker"),
            new Env("E8 全員用戰爭市場", "weaker", "weaker", "weaker"),
            new Env("E9 追單＋假貨",     "hunter", "weaker", "weaker"),
            new Env("E10 假貨＋戰爭市場","weaker", "weaker", "weaker"),
        };

        static Program()
        {
            Envs[6].FakeAll();
            Envs[7].WarAll();
            Envs[8].F(1);
            Envs[9].FakeAll().WarAll();
        }

        private static Bot MakeBot(int id, Env e, int idx)
        {
            var b = new Bot(id, e.Opp[idx]);
            if (e.Fake[idx]) b.Fake = true;
            if (e.War[idx]) b.WarMarket = true;
            return b;
        }

        private static Res RunOne(int envIndex, AiSkill skill)
        {
            return RunOne(envIndex, skill, AiKnobs.Of(skill), false);
        }

        /// <summary>掃描模式用：直接餵一組參數，不經過難度表。</summary>
        private static Res RunOne(int envIndex, AiSkill skill, AiKnobs knobs, bool useOverride)
        {
            var env = Envs[envIndex];
            var sim = new MatchSim(Seats, envIndex + 1);
            var ai = new DealerAi(0, skill);
            ai.UseKnobOverride = useOverride;
            ai.KnobOverride = knobs;
            var bots = new Bot[Seats];
            for (int i = 1; i < Seats; i++) bots[i] = MakeBot(i, env, i - 1);

            var r = new Res { Env = envIndex };
            double nextAi = 0.0;
            var seenOrders = new Dictionary<int, Order>();

            while (sim.Running && sim.T < MaxT)
            {
                // ---- 1) 決策 ----
                if (sim.T + 1e-9 >= nextAi)
                {
                    nextAi = sim.T + AiPeriod;
                    try { ai.Tick(sim); }
                    catch (Exception ex)
                    {
                        r.Exceptions++;
                        if (r.FirstException == null) r.FirstException = ex.GetType().Name + ": " + ex.Message;
                    }
                }
                for (int i = 1; i < Seats; i++)
                {
                    try { bots[i].Tick(sim); }
                    catch (Exception ex)
                    {
                        r.Exceptions++;
                        if (r.FirstException == null) r.FirstException = "BOT " + ex.GetType().Name + ": " + ex.Message;
                    }
                }

                // ---- 2) 推進 ----
                sim.Update(Dt);

                // ---- 3) 事件 ----
                List<SimEvent> evs = sim.DrainEvents();
                for (int k = 0; k < evs.Count; k++)
                {
                    var e = evs[k];
                    if (e.Kind == "sale" && e.A == 0) { r.Sales++; r.Revenue += e.C; }
                    else if (e.Kind == "sale") r.OthersSales++;
                    else if (e.Kind == "craft" && e.A == 0)
                    {
                        r.Crafts++;
                        if (e.C == 1) r.FakeUsed = true;
                    }
                }

                // ---- 4) 掛單帳本（掛高於願付上限 = 永遠賣不掉，是 AI 最常見的笨錯）----
                var now = new Dictionary<int, Order>();
                for (int i = 0; i < sim.Orders.Count; i++)
                {
                    var o = sim.Orders[i];
                    if (o.Seller == 0) now[o.Id] = o;
                }
                foreach (KeyValuePair<int, Order> kv in now)
                {
                    if (seenOrders.ContainsKey(kv.Key)) continue;
                    var o = kv.Value;
                    int ceil = CeilingIntel(sim, o);
                    r.Orders++;
                    if (o.Price > ceil) r.OverCeiling++;
                    seenOrders[kv.Key] = o;
                }
                var gone = new List<int>();
                foreach (KeyValuePair<int, Order> kv in seenOrders)
                    if (!now.ContainsKey(kv.Key)) gone.Add(kv.Key);
                for (int i = 0; i < gone.Count; i++)
                {
                    // 成交的單會被移出 Orders，但成品會變成 InArsenal → 只有「沒賣掉」才算撤單
                    var o = seenOrders[gone[i]];
                    var it = sim.FindItem(0, o.ItemId);
                    bool sold = (it == null) || it.InArsenal;
                    if (!sold) r.Cancels++;
                    seenOrders.Remove(gone[i]);
                }

                var p0 = sim.P(0);
                if (p0 != null)
                {
                    if (p0.Bonds[0] + p0.Bonds[1] > 0) r.BondUsed = true;
                }
                for (int k = 0; k < 6; k++)
                    if (sim.FundLeft[k] > sim.T || sim.WSabLeft[k] > sim.T) r.WarUsed = true;
                if (sim.ExclOwner[0] >= 0 || sim.ExclOwner[1] >= 0) r.WarUsed = true;
            }

            r.EndT = sim.T;
            r.Winner = sim.WinnerFaction;
            r.Wealth = sim.WealthOf(0);
            long sum = 0;
            for (int i = 1; i < Seats; i++) sum += sim.WealthOf(i);
            r.OthersAvg = sum / (double)(Seats - 1);
            r.OthersCash = sum;
            var me = sim.P(0);
            if (me != null)
            {
                r.Stock = me.WarehouseTotal();
                r.Bonds = me.Bonds[0] + me.Bonds[1];
            }
            r.Ratio = r.OthersAvg > 0 ? r.Wealth / r.OthersAvg : 0.0;
            return r;
        }

        /// <summary>AI 自己看到的願付上限（和 DealerAi 內部一致：急需 +20%）。</summary>
        private static int CeilingIntel(MatchSim sim, Order o)
        {
            var bp = Blueprints.Get(o.BlueprintId);
            double d = sim.Distress(o.Target);
            double mul = Balance.PayCeilingMul(d);
            if (sim.UrgentBp[(int)o.Target] == o.BlueprintId) mul *= Balance.UrgentPriceBonus;
            return (int)Math.Floor(bp.Price * mul);
        }

        private static double Median(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            var c = new List<double>(xs);
            c.Sort();
            int n = c.Count;
            return (n % 2 == 1) ? c[n / 2] : (c[n / 2 - 1] + c[n / 2]) * 0.5;
        }

        private static double Min(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            double m = xs[0];
            for (int i = 1; i < xs.Count; i++) if (xs[i] < m) m = xs[i];
            return m;
        }

        private static double Max(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            double m = xs[0];
            for (int i = 1; i < xs.Count; i++) if (xs[i] > m) m = xs[i];
            return m;
        }

        /// <summary>掃描模式的欄位設定。只認已知欄位，打錯會回報而不是默默忽略。</summary>
        private static bool ApplyKnob(ref AiKnobs k, string key, string val)
        {
            var ci = CultureInfo.InvariantCulture;
            double d; int n; bool b;
            bool okD = double.TryParse(val, NumberStyles.Float, ci, out d);
            bool okI = int.TryParse(val, NumberStyles.Integer, ci, out n);
            bool okB = bool.TryParse(val, out b);
            switch (key)
            {
                case "Think": if (!okD) return false; k.Think = d; return true;
                case "StaleSecs": if (!okD) return false; k.StaleSecs = d; return true;
                case "Undercut": if (!okB) return false; k.Undercut = b; return true;
                case "WatchUrgent": if (!okB) return false; k.WatchUrgent = b; return true;
                case "RouteByWinner": if (!okB) return false; k.RouteByWinner = b; return true;
                case "FakeMax": if (!okI) return false; k.FakeMax = n; return true;
                case "UseBonds": if (!okB) return false; k.UseBonds = b; return true;
                case "BondMinProb": if (!okD) return false; k.BondMinProb = d; return true;
                case "WarLevel": if (!okI) return false; k.WarLevel = n; return true;
                case "UseSealed": if (!okB) return false; k.UseSealed = b; return true;
                case "SealedFactor": if (!okD) return false; k.SealedFactor = d; return true;
                case "Reserve": if (!okI) return false; k.Reserve = n; return true;
                case "MaxOrders": if (!okI) return false; k.MaxOrders = n; return true;
                case "MaxStock": if (!okI) return false; k.MaxStock = n; return true;
                case "AskMul": if (!okD) return false; k.AskMul = d; return true;
                case "Concentration": if (!okB) return false; k.Concentration = b; return true;
            }
            return false;
        }

        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            var fl = CultureInfo.InvariantCulture;

            string detail = null;
            var sets = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--detail" && i + 1 < args.Length) detail = args[i + 1];
                if (args[i] == "--set" && i + 1 < args.Length) sets.Add(args[i + 1]);
                // v2.7 任務 A/B：--nomissionai = 電腦商人領卡但不追任務（行為回到 v2.6）
                if (args[i] == "--nomissionai") Balance.EnableMissionAi = false;
            }

            // ---- 掃描模式：--set "名稱|k=v,k=v" 可重複，基準是 Normal ----
            if (sets.Count > 0)
            {
                Console.WriteLine("=== 參數掃描（基準 = Normal，座位 0 = AI，1-3 = 凍結標準 Bot）===");
                Console.WriteLine("名稱                 財富中位數  財富比中位  財富比範圍   成交  時長");
                foreach (string s in sets)
                {
                    var kn = AiKnobs.Of(AiSkill.Normal);
                    string nm = s;
                    string spec = "";
                    int bar = s.IndexOf('|');
                    if (bar >= 0) { nm = s.Substring(0, bar); spec = s.Substring(bar + 1); }

                    var bad = new List<string>();
                    foreach (string part in spec.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = part.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = part.Substring(0, eq).Trim();
                        string val = part.Substring(eq + 1).Trim();
                        if (!ApplyKnob(ref kn, key, val)) bad.Add(key);
                    }
                    if (bad.Count > 0) { Console.WriteLine(nm + "  未知參數: " + string.Join(",", bad)); continue; }

                    var wealth = new List<double>();
                    var ratio = new List<double>();
                    var lens = new List<double>();
                    var sales = new List<double>();
                    for (int e = 0; e < Envs.Length; e++)
                    {
                        var r = RunOne(e, AiSkill.Normal, kn, true);
                        wealth.Add(r.Wealth); ratio.Add(r.Ratio); lens.Add(r.EndT); sales.Add(r.Sales);
                    }
                    Console.WriteLine(string.Format(fl, "{0,-20} {1,10:N0} {2,11:N2}  {3,5:N2}~{4,-6:N2} {5,5:N0}  {6:N0}-{7:N0}s",
                        nm, Median(wealth), Median(ratio), Min(ratio), Max(ratio), Median(sales), Min(lens), Max(lens)));
                }
                return 0;
            }

            var skills = new[] { AiSkill.Easy, AiSkill.Normal, AiSkill.Hard, AiSkill.Champion };
            var names = new[] { "Easy 新手", "Normal 一般", "Hard 困難", "Champion 冠軍" };

            Console.WriteLine("=== 遊戲內建 AI 商人 × 10 環境（座位 0 = AI，座位 1-3 = 凍結標準 Bot）===");
            Console.WriteLine("項目               財富中位數   財富比中位   財富比範圍      成交  掛單  超上限  撤單  時長");
            var all = new List<Res[]>();

            for (int s = 0; s < skills.Length; s++)
            {
                var rs = new Res[Envs.Length];
                var wealth = new List<double>();
                var ratio = new List<double>();
                int sales = 0, orders = 0, over = 0, cancels = 0, exc = 0;
                var len = new List<double>();
                bool fake = false, bond = false, war = false;
                string firstExc = null;

                for (int e = 0; e < Envs.Length; e++)
                {
                    rs[e] = RunOne(e, skills[s]);
                    wealth.Add(rs[e].Wealth);
                    ratio.Add(rs[e].Ratio);
                    sales += rs[e].Sales; orders += rs[e].Orders;
                    over += rs[e].OverCeiling; cancels += rs[e].Cancels;
                    exc += rs[e].Exceptions;
                    len.Add(rs[e].EndT);
                    fake |= rs[e].FakeUsed; bond |= rs[e].BondUsed; war |= rs[e].WarUsed;
                    if (firstExc == null && rs[e].FirstException != null) firstExc = rs[e].FirstException;
                }
                all.Add(rs);

                Console.WriteLine(string.Format(fl,
                    "{0,-16} {1,10:N0} {2,11:N2}  {3,6:N2}~{4,-6:N2} {5,6:N0} {6,5:N0} {7,7:N0} {8,5:N0}  {9:N0}-{10:N0}s",
                    names[s], Median(wealth), Median(ratio), Min(ratio), Max(ratio),
                    sales / (double)Envs.Length, orders / (double)Envs.Length,
                    over / (double)Envs.Length, cancels / (double)Envs.Length,
                    Min(len), Max(len)));

                Console.WriteLine(string.Format(fl,
                    "                  例外={0}  假貨={1} 債券={2} 戰爭市場={3}{4}",
                    exc, fake ? "會" : "不會", bond ? "會" : "不會", war ? "會" : "不會",
                    firstExc != null ? ("  第一個例外：" + firstExc) : ""));
            }

            // ---- 逐環境明細（--detail <skill>）----
            if (detail != null)
            {
                int idx = -1;
                for (int s = 0; s < skills.Length; s++)
                    if (string.Equals(names[s], detail, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(skills[s].ToString(), detail, StringComparison.OrdinalIgnoreCase)) idx = s;
                if (idx >= 0)
                {
                    Console.WriteLine();
                    Console.WriteLine("--- " + names[idx] + " 逐環境 ---");
                    Console.WriteLine("環境                    財富    營收   三家平均 財富比  成交 對手成交 尾盤庫存 債券 時長");
                    var rs = all[idx];
                    for (int e = 0; e < rs.Length; e++)
                    {
                        var r = rs[e];
                        Console.WriteLine(string.Format(fl,
                            "{0,-20} {1,7:N0} {2,6:N0} {3,8:N0} {4,7:N2} {5,4:N0} {6,7:N0} {7,8:N0} {8,4:N0} {9,5:N0}s",
                            Envs[e].Name, r.Wealth, r.Revenue, r.OthersAvg, r.Ratio,
                            r.Sales, r.OthersSales, r.Stock, r.Bonds, r.EndT));
                    }
                }
            }

            // ---- 決定性（同一環境跑兩次必須逐位相同）----
            var a1 = RunOne(0, AiSkill.Champion);
            var a2 = RunOne(0, AiSkill.Champion);
            bool det = a1.EndT.Equals(a2.EndT) && a1.Wealth == a2.Wealth && a1.Sales == a2.Sales
                       && a1.Orders == a2.Orders && a1.Winner == a2.Winner;
            Console.WriteLine();
            Console.WriteLine("決定性（Champion / E1 跑兩次逐位相同）= " + det);
            return det ? 0 : 1;
        }
    }
}
