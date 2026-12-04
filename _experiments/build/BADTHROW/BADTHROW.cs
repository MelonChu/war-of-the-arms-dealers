// 負向測試 1／2：這份提交「每次 Tick 都丟例外」。
// 用途：證明跑道會把例外數記錄下來、而且**不會整個崩掉**（rubric §4 D6）。
// 它不參賽、不會出現在成績表上。
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        public void Tick(MatchSim sim, int me)
        {
            if (!sim.Running) return;
            throw new InvalidOperationException("故意的例外，用來測試跑道");
        }
    }
}
