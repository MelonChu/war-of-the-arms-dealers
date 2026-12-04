// 負向測試 2／2：這份提交「幻想 API」+ 語法錯誤。
// 用途：證明編譯失敗會被乾淨地記錄成 results\<Label>.compile_failed.txt，
// 而且**不會**污染其他提交的編譯（每份提交各自一個 csproj）。
//
// 這裡故意犯的錯，正是我預期八家最常犯的兩種：
//   (1) 幻想不存在的 API：sim.GetPlayer(me) / p.Gold / sim.CeilPrice(...)
//   (2) 忘了回傳型別（DoXxx 是 string，不是 void 也不是 bool）
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        public void Tick(MatchSim sim, int me)
        {
            var p = sim.GetPlayer(me);          // ← 幻想 API（真實是 sim.P(me)）
            int gold = p.Gold;                  // ← 幻想欄位（真實是 p.Cash）
            if (sim.CeilPrice(0) > gold) return;   // ← 幻想 API
            {
                bool ok = sim.DoBuyMaterial(me, Mat.Iron, 1, false);   // ← string 不能給 bool
            }
        }
    }
}
