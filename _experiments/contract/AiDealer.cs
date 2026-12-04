// ============================================================================
//  _experiments/contract/AiDealer.cs
//  「八家 AI 挑戰賽」的題目契約 — v1，凍結於 2026-12-02。
//
//  ⚠️ 這份檔案在 Assets/ 之外，不會進 Unity 建置。
//     它的用途只有兩個：
//       1) 給 _experiments 的評分跑道（獨立 csproj）編譯參賽者的提交
//       2) 當作題目原文的簽名真源（prompt_v1.md 裡的 API 表就是從這裡抄的）
//
//  ⚠️ 修改規則：一旦有任何一家回覆已收到，這份檔案就唯讀。
//     要改就開 v2（AiDealer_v2.cs ＋ prompt_v2.md），並且八家全部重跑。
//
//  參賽者的提交必須是「單一檔案」，內容剛好是：
//      using Profiteer.Sim;
//      namespace Profiteer.Experiment
//      {
//          public sealed class DealerAi : IAiDealer
//          {
//              public void Tick(MatchSim sim, int me) { ... }
//          }
//      }
// ============================================================================
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    /// <summary>
    /// 一個 AI 軍火商的決策介面。
    /// 系統每 0.2 秒呼叫一次 Tick，直到對局結束（約 600 秒，約 3000 次呼叫）。
    /// 實作只能透過 sim 的公開查詢讀狀態、透過 sim.DoXxx 下指令，
    /// 並且只能操作 playerId = me 這一個玩家。
    /// </summary>
    public interface IAiDealer
    {
        /// <summary>
        /// 讀 sim 的公開狀態 → 呼叫 sim.DoXxx 下指令。
        /// 回傳字串（錯誤碼）由呼叫端忽略；實作必須自己先檢查可行性，不可依賴錯誤字串重試。
        /// </summary>
        void Tick(MatchSim sim, int me);
    }
}
