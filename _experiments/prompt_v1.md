# 八家 AI 挑戰賽 — 題目原文（v1，凍結 2026-12-02）

> **這份檔案就是你要貼的東西。**
> 從下面的 `===== PASTE START =====` 到 `===== PASTE END =====` 之間**全部**複製，
> 一整段貼進八家的聊天視窗（一次訊息、不要改字、不要追加自己的說明）。
>
> **貼之前的紀律（照做，不然實驗作廢）：**
> 1. 八家貼**完全相同**的文字，一字不改（連空格都一樣）。
> 2. 每家**只問一次**。不要追問、不要說「這個編譯錯誤幫我修」、不要補充上下文。
> 3. 貼之前先把八家的回應視窗開好，貼完就等，不要中途改題目。
> 4. 收到回覆後，**只複製那個 ```csharp 區塊**，存成
>    `_experiments/submissions/A.cs` … `H.cs`（代號對照表見 rubric_v1.md，**先填代號再看內容**）。
> 5. 順手記錄：它自報的模型名稱、日期、有沒有拒絕/截斷。
>
> 跳過任何一家都是允許的（登入牆、額度、截斷）—— 記成「未參賽」，**不要重貼或換題**。

---

===== PASTE START =====

你是一名資深 C# 遊戲程式設計師。以下是一個已完成遊戲的「純 C# 模擬層」API。你的任務：寫出一個 **AI 軍火商**的決策函式，讓它在 10 分鐘的對局裡替自己賺到最多錢。

## 情境（三句話）

- 玩家是軍火商：買原料、鍛造武器、把武器賣給紅國或藍國，兩國拿這些武器互相打仗。
- 賣給誰，誰就變強；最後勝方的債券每張兌現 1000 金幣，輸方歸零。
- 你要寫的不是「最會打仗的 AI」，而是**最會賺錢的 AI**。

## 你的交付物

一個 C# 檔案，內容只有一個類別：

```csharp
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        public void Tick(MatchSim sim, int me) { /* 你的實作 */ }
        // 你可以自由新增 private 欄位 / private 方法 / private 巢狀型別
    }
}
```

- 目標框架 net10.0、LangVersion 9、Nullable disable、不可用 LINQ（只 `System` 與 `System.Collections.Generic`）。
- `IAiDealer` 介面、`MatchSim`、`PlayerState` 等型別**已經存在，不要重新宣告**。
- 系統每 **0.2 秒**呼叫一次 `Tick(MatchSim sim, int me)`，`sim.T` 由 0 走到約 600（秒），全程約 3000 次呼叫。`me` 是你的玩家 id。
- 你必須自己在欄位記住「上次做決策的時間」，不要每 0.2 秒就全盤重算。

## 硬性禁用（違反即失格、不計分）

1. `System.Random`、`DateTime`、`Environment.TickCount`、`Guid`、任何時間或亂數 API —— 這個模擬必須**決定性**（同一份程式碼跑同一局，結果必須完全相同）。
2. 任何 Unity API、檔案、網路、執行緒、`Console`、`Environment.Exit`、`Task`。
3. `throw`、無上限遞迴、`while(true)`。
4. `static` 可變狀態（多個實例會共用，會互相污染）。
5. **直接修改 `sim` 或 `PlayerState` 的欄位**（例如 `p.Cash -= 100`、`item.InArsenal = true`）。只能呼叫下面的 `DoXxx` 指令與唯讀查詢。

## 可用 API（真實簽名，直接使用）

```csharp
// ── 玩家與局面（全部唯讀）──
PlayerState P(int id);              // p = sim.P(me)
//   p.Cash
//   p.Materials[3]      // [0]=Iron 鐵礦 [1]=Gunpowder 火藥 [2]=Mana 魔力水晶
//   p.Items             // List<Item>  你的倉庫（含已賣出的歷史，用 Owner 與 InArsenal 分辨）
//   p.Crafts            // List<CraftJob> 正在鍛造的槽
//   p.Bonds[2] / p.Volume[2]（賣給該國的累計金額）/ p.CraftSlots（現在有幾槽）
//   p.WarehouseCount(int blueprintId) / p.BondCap(int faction)
//   p.IsBlacklisted(Faction f, double now)
List<PlayerState> sim.Players;

double sim.T;                       // 對局時間（秒）
bool   sim.Running;                 // false = 對局已結束，所有指令都會失敗
Phase  sim.CurPhase;                // Cold=1 / Gunpowder=2 / Forbidden=3
double[] sim.Hp, sim.HpMax;         // 兩國主城血量 [紅, 藍]
double sim.Z;                       // 戰線位置 0(藍國城門) .. 100(紅國城門)，50 = 中線
List<Order> sim.Orders;             // 市場上所有掛單（含別人的）
int[]    sim.UrgentBp;              // 兩國當期急需的藍圖 id（-1 = 無）
double[] sim.UrgentTimer;           // 距離下次換單還有幾秒
int[]    sim.MatStock, sim.MatMax;  // 三種原料場上庫存 / 上限

int  MaterialPrice(Mat m);                      // 現在買 1 個的價格（買越多越貴）
int  MaterialPrice(Mat m, int stockOverride);   // 假設場上庫存是 N 時的價格（可先算成本）
bool IsItemBusy(int itemId);                    // 這件貨已被掛單或暗標鎖住
Item FindItem(int playerId, int itemId);

double Distress(Faction f);         // 該國吃緊程度 0..1（越高越願意付高價）
int BondPrice(Faction f);           // 債券現價（面額 1000）
int BondPriceShown(Faction f, int viewerId);    // 給你看的價（別人可能對你放假價）
int BondSellPrice(Faction f);       // 賣回價（×0.9）

// ── 戰爭市場（v2.5）──
bool WarMarketLocked;                                       // 最後 30 秒 = true，禁止任何干預
bool FundActive(Faction f, int item);
double FundRemaining(Faction f, int item);
int FundCostFor(Faction f, int item);                       // 你現在按下去的實際價格（含連注遞增）
bool WSabActive(Faction f, int item);
double WSabRemaining(Faction f, int item);
bool ExclActive(Faction f);                                 // 該國被別人包場中
double ExclRemaining(Faction f);
ExclAuction AuctionOf(Faction f);                           // 該國正在拍的標的（null = 沒在拍）
int MyExclBid(int playerId, Faction f);                     // 這次拍賣我投過的價格（0 = 沒投）

// ── 靜態資料與公式 ──
Blueprints.All                      // Blueprint[6]：Id/NameZh/Iron/Powder/Mana/CraftTime/Price/PowerMul/Phase/Tag
Blueprints.Get(int id);
Blueprints.Unlocked(int id, int phaseIndex);
Balance.PhaseIndex(sim.CurPhase)                            // 0 / 1 / 2（= 已解鎖階段 - 1）
Balance.CeilingPrice(Blueprint bp, double distress)         // 該國願付的「單價上限」
Balance.UrgentCeilingPrice(Blueprint bp, double distress)   // 該國急需它時的單價上限（再 +20%）
Balance.PhaseAt(double t)

// ── 指令（回傳 null = 成功，否則錯誤字串；你必須自己先檢查，不要靠錯誤字串重試）──
string DoBuyMaterial(int playerId, Mat m, int amount, bool buyMax);
string DoStartCraft(int playerId, int blueprintId, bool fake);
string DoListOrder(int playerId, int itemId, Faction target, int price);
string DoCancelOrder(int playerId, int orderId);
string DoBuyBond(int playerId, Faction f, int amount);
string DoSellBond(int playerId, Faction f, int amount);
string DoSabotage(int playerId, int skill, int targetId, Faction targetFaction);
string DoFundWar(int playerId, Faction f, int item);
string DoWarSabotage(int playerId, int item, Faction f);
string DoBidExclusive(int playerId, Faction f, int price);
string DoSubmitSealedBid(int playerId, int eventId, int[] itemIds, int totalPrice);

// ── 型別與列舉 ──
enum Faction { Red = 0, Blue = 1 }
enum Mat     { Iron = 0, Gunpowder = 1, Mana = 2 }
enum Phase   { Cold = 1, Gunpowder = 2, Forbidden = 3 }
class Item     { int Id; int BlueprintId; bool Fake; bool InArsenal; int Owner; }
class Order    { int Id; int Seller; Faction Target; int ItemId; int BlueprintId; int Price; double ListedAt; }
class CraftJob { int BlueprintId; bool Fake; double EndTime; int Slot; }
class SealedBid{ int EventId; bool Active; Faction Target; int BlueprintId; int Quantity; int MaxBudget; double EndTime; }
```

## 你必須知道的 14 條規則

1. 一件貨要成交，**掛單單價必須 ≤ 該國願付上限**：`Balance.CeilingPrice(bp, sim.Distress(f))`，該國急需該藍圖時改用 `Balance.UrgentCeilingPrice(...)`。掛得比上限高就**永遠不會成交**。
2. 該國挑貨的優先順序是 **戰力/價格比（`PowerMul ÷ Price`）由高到低**，不是價格由低到高。
3. 該國每一波有固定採購預算；**單張訂單價格 > 該國當波預算 → 直接跳過**（很貴的貨即使在上限內也賣得很慢）。
4. 你同時最多 **6 張**掛單；同一件貨同時只能掛一張；**撤單免費、隨時可撤**，撤單後重掛會更新掛單時間。
5. 原料**買越多單價越貴**（場上庫存越少越貴，最高 3 倍），場上庫存每 5 秒補一次。
6. 藍圖依階段解鎖（第 1/2/3 階段各 150 秒）：`Blueprints.Unlocked(id, Balance.PhaseIndex(sim.CurPhase))`。
7. 你的鍛造槽數量隨累計銷售額成長（2 → 3 → 4 槽），`p.CraftSlots` 就是現在的上限。
8. **假貨（偷工減料）**：材料減半（向上取整）、鍛造時間 ×0.6、售價一樣，但士兵上陣有 **65% 炸膛**（等於白花該國預算）。炸膛會累積懷疑度，曝光後該國把你列入黑名單 **45 秒**，敵國也會跟著起疑。
9. 被某國黑名單期間**不能掛該國的單**（`p.IsBlacklisted`）。
10. 債券：只有**勝方**的債券在結算時兌現（每張 1000）；買價隨局勢在 150–850 浮動；賣回只有 0.9 倍（來回必虧）。
11. 債券上限 = `2 + 你賣給該國的金額 ÷ 1500`（`p.BondCap(f)`）→ 想重注就得先真的出貨。
12. 暗標急單：每 60 秒開一次、窗口 10 秒、一次 2 件、**最低價得標**、上限是建議售價 ×1.9（`sim.Bid.MaxBudget`）。
13. 戰爭市場：注資（item 0 軍餉 / 1 城防 / 2 徵兵令）、破壞（item 0 斷糧道 / 1 炸掉該國 3 件庫存 / 2 賄賂守將）、包場（`DoBidExclusive`，最高價得標）。個人冷卻：注資 20 秒、破壞 35 秒；**最後 30 秒全部禁止**（`sim.WarMarketLocked`）。
14. 暗算：skill 0 = 收買檢驗官（80G，查目標在該國的貨有沒有假貨）、1 = 商業間諜（60G，10 秒內看到目標的債券數）、2 = 散播謠言（100G，15 秒內該國債券對別人顯示價 ×0.75）。冷卻 45 秒；被暗算的人會拿到 35 秒護盾。

## 七個必做決策點（缺一項就扣分，七項全部都要做）

1. **買料**：決定買哪一種、買幾個（要考慮單價隨庫存上升、每 5 秒補貨、以及保留現金水位）。
2. **生產**：決定現在造哪一把藍圖（要考慮階段解鎖、每槽每秒金幣、當期急需、材料買不買得起）。
3. **掛單與定價**：決定賣給紅國還是藍國、單價訂多少（要用願付上限與急需加成，不要掛永遠賣不掉的價格）。
4. **撤單與重掛**：偵測「滯銷」（掛了多久沒成交、該國已不急需、出現更高的上限）並重新喊價。
5. **邊界與安全**：材料不夠、鍛造槽滿、現金不夠、掛單已滿 6 張、被黑名單、被包場、對局已結束 → 你的程式**不得 throw**，也**不得送出會失敗的指令**（先檢查再下單）。
6. **假貨**：明確決定「用 / 不用 / 什麼情況用」，並在程式裡控制懷疑度風險。
7. **債券與戰爭市場**：明確決定什麼時候押哪一國的債券、要不要用注資／破壞／包場（含冷卻與最後 30 秒禁止）。

## 輸出格式（嚴格）

只回**一個** ```csharp 程式碼區塊，裡面是那個檔案的完整內容。
不要解釋、不要寫 `Main`、不要寫測試、不要寫 `csproj`、不要拆成多個檔案、不要重新宣告 `IAiDealer`。
如果你覺得題目有問題，直接照你的最佳判斷寫，**不要反問**。

## 你會被怎麼評分（一句話）

八份提交會放進同一個決定性模擬器，在固定種子下各跑完整對局，比：能不能第一次就編譯、有沒有違規、七個決策點是否處理、平均營收、對局時長是否正常。

===== PASTE END =====

---

## 代號登記表（貼之前先填，貼完不要回頭改）

| 代號 | 家 | 它自報的模型名稱 | 日期 | 有無被截斷/拒絕 | 備註 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| A | ChatGPT | | | | |
| B | DeepSeek | | | | |
| C | Gemini | | | | |
| D | Perplexity | | | | |
| E | Microsoft Copilot | | | | |
| F | Kimi | | | | |
| G | Qwen | | | | |
| H | Grok | | | | |

> 這張表**只有你**要維護。評分時我會把提交檔重新命名成 A–H 的盲名（其實表上本來就是代號），
> 我不會去查「哪個代號是哪一家」，直到成績表印出來為止。
