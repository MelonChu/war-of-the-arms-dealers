// ============================================================================
//  Profiteer: Double-Dealing — 純 C# 模擬層（不依賴 UnityEngine）
//  這個資料夾裡的檔案可以被獨立的 console 專案編譯，用於離線平衡驗證。
//  數值唯一真源：Balance 類（對應設計文件 §4.9）
// ============================================================================
using System;
using System.Collections.Generic;

namespace Profiteer.Sim
{
    public enum Faction { Red = 0, Blue = 1 }
    public enum Mat { Iron = 0, Gunpowder = 1, Mana = 2 }
    public enum Phase { Cold = 1, Gunpowder = 2, Forbidden = 3 }

    /// <summary>v2.4 四大戰術標籤（§2.1）。</summary>
    public enum TacticalTag : byte
    {
        Assault = 0,    // 突擊：鐵劍、狂暴藥水
        Heavy = 1,      // 重裝：圓盾
        Piercing = 2,   // 穿甲：步槍、魔導雷射
        Siege = 3       // 攻城：火砲
    }

    /// <summary>v2.4「當期急需」原因（§3.2）。</summary>
    public enum UrgentReasonTag : byte
    {
        PushFront = 0,      // 推線主力
        DefendCastle = 1,   // 守城急需
        SiegePush = 2,      // 破城急需
        AntiShield = 3,     // 急需破盾
        AntiHeavyFire = 4,  // 反制重火
        AntiRush = 5        // 克制突擊
    }

    /// <summary>軍火藍圖（靜態資料）。</summary>
    public class Blueprint
    {
        public int Id;
        public string Key;        // 對應美術檔名 wpn_sword 等
        public string NameZh;
        public string NameEn;
        public int Iron, Powder, Mana;
        public float CraftTime;
        public int Price;         // 建議售價
        public float PowerMul;    // 戰場戰力倍率
        public int Phase;         // 解鎖階段 1..3
        public bool AbsorbFirstHit; // 圓盾：吸收一次攻擊
        public TacticalTag Tag;     // v2.4 戰術標籤

        public int MaterialCostAt(int[] basePrices) => Iron * basePrices[0] + Powder * basePrices[1] + Mana * basePrices[2];
    }

    public static class Blueprints
    {
        public static readonly Blueprint[] All =
        {
            // 注意：PowerMul / Price（戰力／金幣）必須「隨階段遞增」，否則 AI 依
            // Score=Power/Price 排序時永遠只買最便宜的鐵劍，二、三階段軍火會變成死內容。
            new Blueprint { Id=0, Key="wpn_sword",  NameZh="鐵劍",     NameEn="Iron Sword",  Iron=3, Powder=0, Mana=0, CraftTime=3.0f, Price=60,  PowerMul=1.25f, Phase=1, Tag=TacticalTag.Assault },
            new Blueprint { Id=1, Key="wpn_shield", NameZh="圓盾",     NameEn="Round Shield",Iron=2, Powder=1, Mana=0, CraftTime=3.5f, Price=85,  PowerMul=1.77f, Phase=1, Tag=TacticalTag.Heavy, AbsorbFirstHit=true },
            new Blueprint { Id=2, Key="wpn_rifle",  NameZh="步槍",     NameEn="Rifle",       Iron=2, Powder=3, Mana=0, CraftTime=5.5f, Price=170, PowerMul=3.54f, Phase=2, Tag=TacticalTag.Piercing },
            new Blueprint { Id=3, Key="wpn_cannon", NameZh="火砲",     NameEn="Cannon",      Iron=4, Powder=3, Mana=0, CraftTime=7.0f, Price=215, PowerMul=4.48f, Phase=2, Tag=TacticalTag.Siege },
            new Blueprint { Id=4, Key="wpn_potion", NameZh="狂暴藥水", NameEn="Rage Potion", Iron=0, Powder=2, Mana=2, CraftTime=5.0f, Price=270, PowerMul=5.63f, Phase=3, Tag=TacticalTag.Assault },
            new Blueprint { Id=5, Key="wpn_laser",  NameZh="魔導雷射", NameEn="Mana Laser",  Iron=3, Powder=2, Mana=3, CraftTime=9.0f, Price=420, PowerMul=8.75f, Phase=3, Tag=TacticalTag.Piercing },
        };

        public static Blueprint Get(int id)
        {
            if (id < 0 || id >= All.Length) return All[0];
            return All[id];
        }

        /// <summary>該階段已解鎖的藍圖編號。</summary>
        public static bool Unlocked(int id, int phase)
        {
            if (id < 0 || id >= All.Length) return false;
            return All[id].Phase <= phase;
        }
    }

    /// <summary>一件成品。</summary>
    public class Item
    {
        public int Id;
        public int BlueprintId;
        public bool Fake;
        public bool FromSealedBid;
        public bool InArsenal;     // 已被某國買走（不在玩家倉庫）
        public int Owner = -1;     // 擁有者；-1 = 已消耗。賣出後仍保留賣家 id 供炸膛追究
    }

    public class CraftJob
    {
        public int BlueprintId;
        public bool Fake;
        public double EndTime;
        public int Slot;
    }

    public class Order
    {
        public int Id;
        public int Seller;
        public Faction Target;
        public int ItemId;
        public int BlueprintId;
        public int Price;
        public double ListedAt;
    }

    public class SealedBid
    {
        public int EventId;
        public bool Active;
        public Faction Target;
        public int BlueprintId;
        public int Quantity;
        public int MaxBudget;
        public double EndTime;
        public double StartTime;
    }

    public class SealedBidEntry
    {
        public int PlayerId;
        public int TotalPrice;
        public int[] ItemIds;
        public double SubmittedAt;
    }

    /// <summary>v2.5 獨家供應權拍賣（一次拍賣同時有紅、藍兩個標的）。</summary>
    public class ExclAuction
    {
        public int EventId;
        public Faction Target;
        public double StartTime;
        public double EndTime;
    }

    /// <summary>v2.5 獨家供應權出價（私密，只有主機看得到）。</summary>
    public class ExclEntry
    {
        public int PlayerId;
        public Faction Target;
        public int Price;
        public double SubmittedAt;
    }

    public class PlayerState
    {
        public int Id;
        public string Name = "Player";
        public bool Online = true;
        public bool Surrendered = false;
        /// <summary>
        /// 這一席是電腦商人（由 DealerAi 驅動），不是真人。
        /// 只用來做「還有沒有真人在場」的判定（投降／斷線的結算條件），
        /// 不動任何規則、也不進公開快照。
        /// </summary>
        public bool IsBot = false;

        public int Cash;
        public int[] Materials = new int[3];
        public List<Item> Items = new List<Item>();
        public List<CraftJob> Crafts = new List<CraftJob>();
        public int[] Bonds = new int[2];
        public int[] Volume = new int[2];
        public float[] Suspicion = new float[2];
        public double[] BlacklistUntil = new double[2];
        public double SabotageCooldownUntil;
        public double ShieldUntil;
        public double LastReliefAt = -999;

        // ---- v2.5 戰爭市場 ----
        public double FundCooldownUntil;    // 軍費注資個人冷卻（20 秒）
        public double WSabCooldownUntil;    // 破壞合約個人冷卻（35 秒）
        public double ExclBidUntil = -1;    // 本次拍賣「已投標」的冷卻（避免同一次重複投）

        // 間諜結果（只有自己看得到）
        public int SpyTarget = -1;
        public int[] SpyBonds = new int[2];
        public double SpyUntil = -1;

        public int TotalVolume { get { return Volume[0] + Volume[1]; } }

        /// <summary>v2.7 隱藏個人任務（三張卡 ＋ 計數器）。伺服器私有，不進公開快照。</summary>
        public MissionState Missions = new MissionState();

        public int CraftSlots
        {
            get
            {
                int v = TotalVolume;
                if (v >= Balance.Slot4UnlockVolume) return 4;
                if (v >= Balance.Slot3UnlockVolume) return 3;
                return Balance.BaseCraftSlots;
            }
        }

        public int BondCap(int faction)
        {
            return Balance.BaseBondCap + Volume[faction] / Balance.VolumePerExtraBond;
        }

        public int LiveBonds(int faction) { return Bonds[faction]; }
        public bool IsBlacklisted(Faction f, double now) { return now < BlacklistUntil[(int)f]; }
        public bool HasShield(double now) { return now < ShieldUntil; }

        public int WarehouseCount(int blueprintId)
        {
            int n = 0;
            for (int i = 0; i < Items.Count; i++)
                if (Items[i].Owner == Id && !Items[i].InArsenal && Items[i].BlueprintId == blueprintId) n++;
            return n;
        }

        public int WarehouseTotal()
        {
            int n = 0;
            for (int i = 0; i < Items.Count; i++) if (Items[i].Owner == Id && !Items[i].InArsenal) n++;
            return n;
        }
    }

    /// <summary>所有平衡常數的唯一真源（設計文件 §4.9）。</summary>
    public static class Balance
    {
        // 對局
        public const double MatchDuration = 600.0;
        public const double PhaseLength = 150.0;
        public const double FinalSprintWarning = 150.0;     // 最後 150 秒：全面總攻
        public const double FinalSprintDriftMax = 2.0;      // 總攻時戰線強制漂移上限 / 波
        public const double FinalSprintSiegeCap = 0.15;     // 總攻時單波攻城傷害上限

        // 縮放
        public static double StockScale(int n) { return 1.0 + 0.45 * (n - 2); }
        public static double BudgetScale(int n) { return 1.0 + 0.40 * (n - 2); }
        public static double HpScale(int n) { return 1.0 + 0.35 * (n - 2); }

        // 戰場
        public const int UnitsPerWave = 2;
        public const double WarTick = 3.0;
        public const int SolderBasePower = 10;
        public const double UnarmedMul = 0.85;
        public const int BaseHp = 1000;
        public const double FrontlineStart = 50.0;
        public const double CastleRedZ = 8.0;
        public const double CastleBlueZ = 92.0;
        public static readonly double[] OutpostZ = { 25.0, 50.0, 75.0 };
        public const double OutpostCaptureOffset = 4.0;
        public const double OutpostPowerBonus = 0.10;
        public const double PushCoef = 2.5;
        public const double PushClamp = 2.0;
        public const double SiegeCoef = 2.0;
        public const double SiegeMaxHpFraction = 0.08;   // 單波攻城傷害上限（防止高階軍火一波秒城）
        public const double FakeBackfireChance = 0.65;
        public const double FakeBackfireDoublePenalty = 0.70; // 同波另一兵 ×0.7
        public const double ShieldAbsorbMul = 0.0;            // 圓盾：該兵第一次受擊不計
        public static readonly double[] PhasePowerMul = { 1.0, 1.5, 2.2 };
        public static readonly double[] PhaseSiegeMul = { 1.0, 1.0, 2.0 };
        /// <summary>第三階段「禁忌武器期」戰爭失控：戰線推進速度大幅提升，強制分出勝負。</summary>
        public static readonly double[] PhasePushMul = { 1.0, 1.3, 1.8 };
        public static readonly int[] PhaseBudget = { 0, 60, 140, 240 }; // index by phase

        // ---- v2.4 武器戰術剋制（§2.2）----
        public const double CounterAdvantageMul = 1.25;   // 優勢剋制
        public const double CounterDisadvantageMul = 0.85; // 劣勢被剋
        public const double ShieldDefendBonus = 1.15;     // 圓盾守城特化
        public const double CannonPushBonus = 1.15;       // 火砲壓境特化
        public const double CannonSiegeBonus = 1.40;      // 火砲攻城傷害加成
        public const double LaserEnemyOutpostMul = 0.5;   // 魔導雷射：敵方有效據點數減半
        public const double CrisisRedZ = 20.0;            // 紅國被壓到家門口
        public const double CrisisBlueZ = 80.0;           // 藍國被壓到家門口
        public const double PushRedZ = 55.0;              // 紅國過中線壓境（火砲特化）
        public const double PushBlueZ = 45.0;             // 藍國過中線壓境（火砲特化）
        public const double BreachRedZ = 75.0;            // 紅國壓到敵城門（急需用）
        public const double BreachBlueZ = 25.0;           // 藍國壓到敵城門

        // ---- v2.4 當期急需（§3）----
        public const double UrgentRefreshInterval = 30.0;
        public const int UrgentRecentWindow = 8;          // 最近 8 件上陣裝備（4 波）
        public const double UrgentPriceBonus = 1.20;      // 願付單價上限 +20%
        public const double UrgentScoreBonus = 1.35;      // 採購優先權重 +35%

        // 原料
        public static readonly int[] MaterialBasePrice = { 10, 25, 50 };
        public static readonly int[] MaterialBaseMax = { 60, 40, 24 };
        public const double MaterialRestockInterval = 5.0;
        public const double MaterialRestockRatio = 0.18;
        public const double PriceAlpha = 2.0;

        // 經濟
        public const int StartingCash = 800;
        public const int BaseCraftSlots = 2;
        public const int Slot3UnlockVolume = 300;
        public const int Slot4UnlockVolume = 800;
        public const int MaxOrders = 6;
        public const int ReliefCash = 100;
        public const int ReliefThreshold = 100;
        public const double ReliefInterval = 60.0;

        // 假貨
        public const double SuspicionPerBackfire = 35.0;
        public const double SuspicionPerSealedFake = 20.0;
        public const double CrossFactionSuspicion = 25.0;
        public const double BlacklistDuration = 45.0;

        // AI 採購
        public const double AiPurchaseInterval = 3.0;
        public const double AiPanicInterval = 1.5;
        public const double AiBudgetCarryMul = 2.0;        // 預算最多累積到 2 波
        public const double AiCeilingDistressBonus = 1.5;   // 越吃緊，願付單價上限最高 ×2.5
        public const double AiBudgetDistressBonus = 2.0;    // 越吃緊，每波預算最高 ×3.0

        // 債券
        public const int BondPayout = 1000;
        public const double BondSlipPerBond = 0.015;
        public const double BondSlipClamp = 0.25;
        public const int BondPriceMin = 150;
        public const int BondPriceMax = 850;
        public const double BondSellRatio = 0.9;
        public const int BaseBondCap = 2;
        public const int VolumePerExtraBond = 1500;

        // 暗算
        public const double SabotageCooldown = 45.0;
        public const int CostInspector = 80;
        public const int CostSpy = 60;
        public const int CostRumor = 100;
        public const int InspectorWrongFine = 50;
        public const double ShieldDuration = 35.0;
        public const double RumorDuration = 15.0;
        public const double RumorPriceMul = 0.75;

        // ================================================================
        //  v2.7 隱藏個人任務（規格：Assets/Design/v2.7_Missions.md）
        //  ⚠️ 獎金「只在結算時計入」，不進局中現金 → 局中經濟與 543 秒基準線一格都不動。
        // ================================================================
        public static bool EnableMissions = true;
        /// <summary>
        /// 電腦商人要不要「照自己的任務卡調整打法」。
        /// 關掉之後它們仍然會領卡、也照樣在結算時領獎金，只是行為回到 v2.6 的純市場邏輯。
        /// （_aiTune 用它做 A/B，確認任務不影響難度曲線。）
        /// </summary>
        public static bool EnableMissionAi = true;
        /// <summary>
        /// 三段獎金。上限 = 400+800+1,600 = 2,800G（人人相同）。
        /// 校準依據：`_harness --missions`（4 人正常局 × 8 種子，模擬 Bot 完全不理任務）
        /// → 任務獎金佔最終財富約 25%，落在「有影響但不決定勝負」的區間。
        /// 如果你們實測覺得太無感就往上加、太搶戲就往下砍，只改這三個數字即可。
        /// </summary>
        public const int MissionTier1Reward = 400;
        public const int MissionTier2Reward = 800;
        public const int MissionTier3Reward = 1600;
        public const double MissionEarlyWin = 90.0;          // 「開局衝刺」的時間窗
        public const double MissionPreSprintFrom = 450.0;    // 「總攻前爆量」的時間窗（450–510）
        public const double MissionPreSprintTo = 510.0;
        public const double MissionFinalFrom = 540.0;        // 「終局衝刺」的時間窗
        public const int MissionCheapBondPrice = 350;        // 「抄底」的判定價
        public const double MissionCheapSaleRatio = 0.85;    // 「薄利多銷」的判定價
        public const double MissionNoDiscountRatio = 1.05;   // 「不打折」的判定價

        public static int MissionReward(int tier)
        {
            if (tier <= 1) return MissionTier1Reward;
            if (tier >= 3) return MissionTier3Reward;
            return MissionTier2Reward;
        }

        // 暗標
        public const double SealedBidFirstAt = 60.0;
        public const double SealedBidEvery = 60.0;
        public const double SealedBidWindow = 10.0;
        public const int SealedBidQuantity = 2;
        public const double SealedBidPriceMul = 1.9;

        // ================================================================
        //  v2.5 戰爭市場（第三條槓桿）— 規格：Assets/Design/v2.5_WarMarket.md §6
        // ================================================================
        // 三個獨立開關：關掉任何一項，行為必須與 v2.4 完全一致（回歸紅線 §10.2 情境①）
        // ⚠️ 用 static（不是 const）：離線驗證台要能在同一支程式裡做 A/B 對比。
        public static bool EnableWarMarket = true;
        public static bool EnableFund = true;
        public static bool EnableWarSabotage = true;
        public static bool EnableExclusive = true;
        public const double WarMarketLockout = 30.0;   // 最後 30 秒禁止任何干預

        // ---- A. 軍費注資（匿名）----
        public const int FundItemMorale = 0;           // 軍餉：全兵戰力 ×1.10
        public const int FundItemFortify = 1;          // 城防：+8% 血，之後每波 +1.5%
        public const int FundItemLevy = 2;             // 徵兵令：每波多 1 兵（吃該國庫存）
        public const int FundCostMorale = 250;
        public const int FundCostFortify = 260;
        public const int FundCostLevy = 180;
        public const double FundDuration = 60.0;       // 軍餉／城防
        public const double FundLevyDuration = 18.0;   // 徵兵令（6 波）
        public const double FundMoraleMul = 1.10;
        public const double FundFortifyInstantFrac = 0.08;  // 注資瞬間 +8% HpMax
        public const double FundFortifyHealFrac = 0.015;    // 每 WarTick +1.5% HpMax
        public const double FundStackDecay = 30.0;     // 增益結束後 30 秒才降階
        public const int FundStackCap = 3;
        public static readonly double[] FundEscMul = { 1.0, 1.6, 2.2, 2.8 };
        public const double FundPersonalCooldown = 20.0;

        // ---- B. 破壞合約（匿名）----
        public const int WSabItemCutSupply = 0;        // 斷糧道：預算 ×0.60
        public const int WSabItemRaidArsenal = 1;      // 炸軍械庫：燒掉 3 件
        public const int WSabItemBribeGuard = 2;       // 賄賂守將：據點加成失效
        public const int WSabCostCutSupply = 260;
        public const int WSabCostRaidArsenal = 300;
        public const int WSabCostBribeGuard = 220;
        public const double WSabCutSupplyDur = 45.0;
        public const double WSabCutSupplyMul = 0.60;
        public const double WSabBribeGuardDur = 30.0;
        public const int WSabRaidDestroy = 3;
        public const double WSabCooldown = 35.0;

        // ---- C. 獨家供應權 ----
        public const double ExclAuctionFirstAt = 90.0;
        public const double ExclAuctionEvery = 120.0;
        public const double ExclAuctionWindow = 12.0;
        // ⚠️ v2.5 實測修正（規格 §14）：底價 350 → 600G、時長 90 → 60 秒。
        //    原因：包場的主要價值不是「收入」而是「讓該國買不到軍火」，
        //    90 秒可以直接砍掉該國 75% 的進貨量，350G 換到這個效果明顯過強。
        public const int ExclBasePrice = 600;
        public const double ExclDuration = 60.0;
        public const double ExclCeilingBonus = 1.15;

        /// <summary>軍費注資價格（連注遞增，stack 0..3）。</summary>
        public static int FundCost(int item, int stack)
        {
            int baseCost = item == FundItemFortify ? FundCostFortify
                         : (item == FundItemLevy ? FundCostLevy : FundCostMorale);
            int s = stack < 0 ? 0 : (stack > FundStackCap ? FundStackCap : stack);
            return (int)Math.Round(baseCost * FundEscMul[s]);
        }

        public static double FundDurationOf(int item)
        {
            return item == FundItemLevy ? FundLevyDuration : FundDuration;
        }

        public static int WSabCost(int item)
        {
            return item == WSabItemRaidArsenal ? WSabCostRaidArsenal
                 : (item == WSabItemBribeGuard ? WSabCostBribeGuard : WSabCostCutSupply);
        }

        /// <summary>
        /// 該國「吃緊程度」distress ∈ [0,1]：戰線被推到自己家門口 + 自己主城掉血。
        /// 這是「兩頭賺」的引擎：越吃緊的國家願付越高價、也掏出越多預算。
        /// ⚠️ v2.1 原本用「自己主城血量％」當訊號，但主城在攻城開始前永遠是滿血
        ///    → 整場前 6 分鐘兩國付價一樣 → 沒有第二個買方 → 全場一起養肥同一國。
        ///    改用「戰線位置」為主訊號後，戰線一移動就會立刻出現價差。
        /// </summary>
        public static double Distress(double z, double hpRatioF, bool isRedFaction)
        {
            double dist = isRedFaction ? (50.0 - z) : (z - 50.0);   // >0 = 自己被推離中線
            // 死區 12 點：中線附近的拉鋸不觸發溢價，否則兩國永遠互相追平 → 每局都停戰。
            // 超過死區才開始「傾家蕩產買軍火」的搶救，越靠近自己家門口越猛。
            double front = ClampD((dist - 12.0) / 38.0, 0, 1);
            double hp = ClampD(1.0 - hpRatioF, 0, 1);
            return ClampD(0.7 * front + 0.3 * hp, 0, 1);
        }

        /// <summary>
        /// 願付單價上限倍率。基準 1.05（讓玩家有 5% 的喊價空間，也避免「建議售價剛好等於
        /// 上限」時因四捨五入差 1 元就整場賣不掉），吃緊時最高 ×2.55。
        /// </summary>
        public static double PayCeilingMul(double distress)
        {
            return 1.05 + AiCeilingDistressBonus * ClampD(distress, 0, 1);
        }

        /// <summary>該國實際願付的單價上限（整數，UI 顯示用）。</summary>
        public static int CeilingPrice(Blueprint bp, double distress)
        {
            return (int)Math.Floor(bp.Price * PayCeilingMul(distress));
        }

        /// <summary>每波預算倍率（吃緊 → 3 倍，傾家蕩產買軍火）。</summary>
        public static double BudgetDistressMul(double distress)
        {
            return 1.0 + AiBudgetDistressBonus * ClampD(distress, 0, 1);
        }

        public static double AiInterval(double distress)
        {
            return AiPurchaseInterval + (AiPanicInterval - AiPurchaseInterval) * ClampD(distress, 0, 1);
        }

        /// <summary>
        /// v2.4 戰術剋制表（§2.2）。回傳「攻方 atkBp 對上守方 defBp」的戰力倍率。
        /// 獨立查表、不是對稱關係（步槍打圓盾 ×1.25，圓盾打步槍 ×0.85；步槍對火砲雙方皆 ×1.00）。
        /// defBp = -1 代表空手兵。
        /// </summary>
        public static double CounterMul(int atkBp, int defBp)
        {
            switch (atkBp)
            {
                case 0: // 鐵劍（突擊）：剋火砲與空手，被圓盾剋
                    if (defBp == 3 || defBp < 0) return CounterAdvantageMul;
                    if (defBp == 1) return CounterDisadvantageMul;
                    return 1.0;
                case 1: // 圓盾（重裝）：剋突擊，被穿甲剋
                    if (defBp == 0 || defBp == 4) return CounterAdvantageMul;
                    if (defBp == 2 || defBp == 5) return CounterDisadvantageMul;
                    return 1.0;
                case 2: // 步槍（穿甲）：剋重裝與狂暴藥水（萬金油穩定輸出）
                    if (defBp == 1 || defBp == 4) return CounterAdvantageMul;
                    return 1.0;
                case 3: // 火砲（攻城）：沒有剋制對象，被突擊剋
                    if (defBp == 0 || defBp == 4) return CounterDisadvantageMul;
                    return 1.0;
                case 4: // 狂暴藥水（突擊）：剋火砲與魔導雷射，被圓盾與步槍剋
                    if (defBp == 3 || defBp == 5) return CounterAdvantageMul;
                    if (defBp == 1 || defBp == 2) return CounterDisadvantageMul;
                    return 1.0;
                case 5: // 魔導雷射（穿甲）：剋圓盾，被狂暴藥水剋
                    if (defBp == 1) return CounterAdvantageMul;
                    if (defBp == 4) return CounterDisadvantageMul;
                    return 1.0;
            }
            return 1.0;
        }

        /// <summary>v2.4：該國當期急需軍火的願付單價上限（比一般上限再高 20%，§3.3）。</summary>
        public static int UrgentCeilingPrice(Blueprint bp, double distress)
        {
            return (int)Math.Floor(bp.Price * PayCeilingMul(distress) * UrgentPriceBonus);
        }

        /// <summary>該國是否已被壓到「家門口」（紅 z ≤ 20 / 藍 z ≥ 80）。</summary>
        public static bool InCastleCrisis(double z, bool isRedFaction)
        {
            return isRedFaction ? z <= CrisisRedZ : z >= CrisisBlueZ;
        }

        /// <summary>該國是否已「壓到敵城門」（紅 z ≥ 75 / 藍 z ≤ 25）。</summary>
        public static bool AtEnemyGate(double z, bool isRedFaction)
        {
            return isRedFaction ? z >= BreachRedZ : z <= BreachBlueZ;
        }

        /// <summary>圓盾守城特化區（紅 z ≤ 20 / 藍 z ≥ 80）。</summary>
        public static bool InOwnDefendZone(double z, bool isRedFaction)
        {
            return isRedFaction ? z <= CrisisRedZ : z >= CrisisBlueZ;
        }

        /// <summary>火砲壓境特化區（紅 z &gt; 55 / 藍 z &lt; 45）。</summary>
        public static bool InPushZone(double z, bool isRedFaction)
        {
            return isRedFaction ? z > PushRedZ : z < PushBlueZ;
        }

        public static double ClampD(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        public static Phase PhaseAt(double t)
        {
            if (t < PhaseLength) return Phase.Cold;
            if (t < PhaseLength * 2) return Phase.Gunpowder;
            return Phase.Forbidden;
        }

        public static int PhaseIndex(Phase p) { return (int)p - 1; }
    }

    /// <summary>事件（給 UI 播特效／音效／提示）。</summary>
    public class SimEvent
    {
        public string Kind;     // backfire / sale / craft / exposure / phase / sealed / siege ...
        public int A, B, C;
        public string Text;
        public SimEvent(string kind, int a = 0, int b = 0, int c = 0, string text = null)
        { Kind = kind; A = a; B = b; C = c; Text = text; }
    }

    /// <summary>確定性亂數（xorshift），伺服器專用。</summary>
    public class Rng
    {
        private uint s;
        public Rng(int seed) { s = (uint)(seed == 0 ? 12345 : seed); }
        public uint NextUInt()
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s;
        }
        public double NextDouble() { return NextUInt() / 4294967296.0; }
        public int Next(int maxExclusive) { return maxExclusive <= 0 ? 0 : (int)(NextUInt() % (uint)maxExclusive); }
        public bool Chance(double p) { return NextDouble() < p; }
    }
}
