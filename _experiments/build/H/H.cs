using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        // 決策節奏與內部狀態（全部實例欄位，無 static 可變）
        private double _lastThinkT = -999.0;
        private double _lastBuyT = -999.0;
        private double _lastCraftT = -999.0;
        private double _lastOrderT = -999.0;
        private double _lastCancelT = -999.0;
        private double _lastBondT = -999.0;
        private double _lastWarT = -999.0;
        private double _lastSabT = -999.0;
        private double _lastFakeDecisionT = -999.0;

        // 個人冷卻追蹤（模擬器不直接暴露，必須自己記）
        private double _nextSabReady = 0.0;
        private double _nextFundReady = 0.0;
        private double _nextWarSabReady = 0.0;
        private double _nextExclReady = 0.0;

        // 策略狀態
        private int _preferredFaction = -1;          // -1 = 動態
        private bool _allowFake = true;
        private int _fakeStreak = 0;
        private double _lastBlacklistCheck = -999.0;
        private int _cashReserveTarget = 800;        // 動態調整
        private int[] _matNeed = new int[3];         // 暫存需求

        // 掛單追蹤（避免重複操作）
        private readonly Dictionary<int, double> _myOrderListedAt = new Dictionary<int, double>(16);
        private readonly Dictionary<int, int> _myOrderPrice = new Dictionary<int, int>(16);
        private readonly Dictionary<int, int> _myOrderFaction = new Dictionary<int, int>(16);

        public void Tick(MatchSim sim, int me)
        {
            if (sim == null || !sim.Running) return;
            if (sim.T < 0.5) return; // 開局緩衝

            PlayerState p = sim.P(me);
            if (p == null) return;

            // 每 1.0 秒做一次主決策（約每 5 次 Tick）
            if (sim.T - _lastThinkT < 1.0) return;
            _lastThinkT = sim.T;

            // 1. 更新策略偏好與現金水位
            UpdateStrategy(sim, p, me);

            // 2. 邊界檢查前置
            int freeSlots = p.CraftSlots - CountActiveCrafts(p);
            int openOrders = CountMyOpenOrders(sim, me);
            int cash = p.Cash;

            // 3. 撤單與重掛（優先清理滯銷）
            if (sim.T - _lastCancelT >= 1.5)
            {
                ManageOrders(sim, p, me, openOrders);
                _lastCancelT = sim.T;
                openOrders = CountMyOpenOrders(sim, me); // 刷新
            }

            // 4. 買料
            if (sim.T - _lastBuyT >= 2.0 && cash > _cashReserveTarget + 120)
            {
                BuyMaterials(sim, p, me, freeSlots);
                _lastBuyT = sim.T;
                cash = p.Cash; // 可能已變
            }

            // 5. 生產
            if (sim.T - _lastCraftT >= 1.2 && freeSlots > 0)
            {
                StartCrafts(sim, p, me, freeSlots);
                _lastCraftT = sim.T;
            }

            // 6. 掛單與定價
            if (sim.T - _lastOrderT >= 1.0 && openOrders < 6)
            {
                ListOrders(sim, p, me, openOrders);
                _lastOrderT = sim.T;
            }

            // 7. 債券
            if (sim.T - _lastBondT >= 3.0)
            {
                ManageBonds(sim, p, me);
                _lastBondT = sim.T;
            }

            // 8. 戰爭市場與暗算
            if (sim.T - _lastWarT >= 2.5 && !sim.WarMarketLocked)
            {
                ManageWarMarket(sim, p, me);
                _lastWarT = sim.T;
            }

            if (sim.T - _lastSabT >= 4.0)
            {
                MaybeSabotage(sim, p, me);
                _lastSabT = sim.T;
            }
        }

        // ─────────────────────────────────────────────
        // 策略更新
        // ─────────────────────────────────────────────
        private void UpdateStrategy(MatchSim sim, PlayerState p, int me)
        {
            // 現金水位：前期保守，後期可以壓低
            if (sim.T < 120.0) _cashReserveTarget = 900;
            else if (sim.T < 300.0) _cashReserveTarget = 600;
            else if (sim.T < 480.0) _cashReserveTarget = 400;
            else _cashReserveTarget = 250;

            // 判斷哪邊比較有機會贏（血量 + 戰線 + 自身出貨量）
            double redHpRatio = sim.HpMax[0] > 0 ? sim.Hp[0] / sim.HpMax[0] : 0.5;
            double blueHpRatio = sim.HpMax[1] > 0 ? sim.Hp[1] / sim.HpMax[1] : 0.5;
            double frontBias = (sim.Z - 50.0) / 50.0; // >0 紅推進

            int myRedVol = p.Volume[0];
            int myBlueVol = p.Volume[1];

            double redScore = redHpRatio * 0.55 + (frontBias > 0 ? frontBias * 0.25 : 0) + (myRedVol > myBlueVol ? 0.15 : 0);
            double blueScore = blueHpRatio * 0.55 + (frontBias < 0 ? -frontBias * 0.25 : 0) + (myBlueVol > myRedVol ? 0.15 : 0);

            if (redScore > blueScore + 0.12) _preferredFaction = 0;
            else if (blueScore > redScore + 0.12) _preferredFaction = 1;
            else _preferredFaction = -1; // 兩邊都賣

            // 假貨決策：中後期、現金緊、且懷疑度可控時使用
            if (sim.T - _lastFakeDecisionT >= 8.0)
            {
                _lastFakeDecisionT = sim.T;
                bool blackRed = p.IsBlacklisted(Faction.Red, sim.T);
                bool blackBlue = p.IsBlacklisted(Faction.Blue, sim.T);
                if (blackRed || blackBlue)
                {
                    _allowFake = false;
                    _fakeStreak = 0;
                }
                else if (sim.T > 180.0 && p.Cash < 1500 && _fakeStreak < 3)
                {
                    _allowFake = true;
                }
                else if (sim.T > 420.0)
                {
                    _allowFake = false; // 後期避免被封
                }
                else
                {
                    _allowFake = (p.Cash < 800);
                }
            }
        }

        // ─────────────────────────────────────────────
        // 買料
        // ─────────────────────────────────────────────
        private void BuyMaterials(MatchSim sim, PlayerState p, int me, int freeSlots)
        {
            // 先算目前庫存與缺口
            int iron = p.Materials[0];
            int powder = p.Materials[1];
            int mana = p.Materials[2];

            int phaseIdx = Balance.PhaseIndex(sim.CurPhase);

            // 估計接下來要造的藍圖需求
            _matNeed[0] = 0; _matNeed[1] = 0; _matNeed[2] = 0;
            int targetCrafts = freeSlots + 1;
            if (targetCrafts > 3) targetCrafts = 3;

            for (int i = 0; i < Blueprints.All.Length; i++)
            {
                Blueprint bp = Blueprints.All[i];
                if (!Blueprints.Unlocked(bp.Id, phaseIdx)) continue;
                // 優先急需或高戰力
                bool urgent = (sim.UrgentBp[0] == bp.Id || sim.UrgentBp[1] == bp.Id);
                if (!urgent && bp.PowerMul < 1.4 && phaseIdx > 0) continue;

                _matNeed[0] += bp.Iron * targetCrafts;
                _matNeed[1] += bp.Powder * targetCrafts;
                _matNeed[2] += bp.Mana * targetCrafts;
                break; // 只取一個代表藍圖
            }

            // 實際缺口
            int needI = _matNeed[0] - iron; if (needI < 0) needI = 0;
            int needP = _matNeed[1] - powder; if (needP < 0) needP = 0;
            int needM = _matNeed[2] - mana; if (needM < 0) needM = 0;

            // 保底庫存
            if (iron < 4) needI = Math.Max(needI, 4 - iron);
            if (powder < 3) needP = Math.Max(needP, 3 - powder);
            if (mana < 2 && phaseIdx >= 1) needM = Math.Max(needM, 2 - mana);

            // 依缺量與價格決定購買量（一次不超過 6，保留現金）
            TryBuyOne(sim, p, me, Mat.Iron, needI);
            TryBuyOne(sim, p, me, Mat.Gunpowder, needP);
            TryBuyOne(sim, p, me, Mat.Mana, needM);
        }

        private void TryBuyOne(MatchSim sim, PlayerState p, int me, Mat m, int need)
        {
            if (need <= 0) return;
            int maxBuy = 6;
            if (need < maxBuy) maxBuy = need;

            // 先用 MaterialPrice 估算，避免一次買太貴
            int price1 = sim.MaterialPrice(m);
            if (price1 <= 0) return;

            int affordable = (p.Cash - _cashReserveTarget) / price1;
            if (affordable <= 0) return;
            if (affordable < maxBuy) maxBuy = affordable;
            if (maxBuy > 4 && price1 > 45) maxBuy = 3; // 貴時少買

            if (maxBuy <= 0) return;

            // 再確認庫存上限
            int stock = sim.MatStock[(int)m];
            int matMax = sim.MatMax[(int)m];
            if (stock <= 0) return;

            string err = sim.DoBuyMaterial(me, m, maxBuy, false);
            // 不依賴錯誤字串重試，失敗就下次再說
        }

        // ─────────────────────────────────────────────
        // 生產
        // ─────────────────────────────────────────────
        private void StartCrafts(MatchSim sim, PlayerState p, int me, int freeSlots)
        {
            if (freeSlots <= 0) return;
            int phaseIdx = Balance.PhaseIndex(sim.CurPhase);

            // 選最佳藍圖：急需 > 高 PowerMul/Price > 階段匹配
            Blueprint best = null;
            double bestScore = -1.0;
            bool bestFake = false;

            for (int i = 0; i < Blueprints.All.Length; i++)
            {
                Blueprint bp = Blueprints.All[i];
                if (!Blueprints.Unlocked(bp.Id, phaseIdx)) continue;

                // 材料是否夠（真貨）
                bool canReal = p.Materials[0] >= bp.Iron && p.Materials[1] >= bp.Powder && p.Materials[2] >= bp.Mana;
                // 假貨材料減半向上取整
                int fIron = (bp.Iron + 1) / 2;
                int fPowder = (bp.Powder + 1) / 2;
                int fMana = (bp.Mana + 1) / 2;
                bool canFake = _allowFake && p.Materials[0] >= fIron && p.Materials[1] >= fPowder && p.Materials[2] >= fMana;

                if (!canReal && !canFake) continue;

                double score = bp.PowerMul / Math.Max(1, bp.Price);
                // 急需加成
                if (sim.UrgentBp[0] == bp.Id || sim.UrgentBp[1] == bp.Id) score *= 1.55;
                // 階段後期偏好高階
                if (phaseIdx >= 2 && bp.Phase == Phase.Forbidden) score *= 1.25;
                if (phaseIdx == 1 && bp.Phase == Phase.Gunpowder) score *= 1.15;

                // 假貨略降分（風險）
                bool useFake = false;
                if (canFake && (!canReal || (p.Cash < 700 && _fakeStreak < 2)))
                {
                    useFake = true;
                    score *= 0.92;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = bp;
                    bestFake = useFake;
                }
            }

            if (best == null) return;

            // 盡量填滿可用槽，但同一藍圖就好
            int toStart = freeSlots;
            if (toStart > 2) toStart = 2; // 保守，避免一次耗光材料

            for (int k = 0; k < toStart; k++)
            {
                // 再確認材料
                if (bestFake)
                {
                    int fi = (best.Iron + 1) / 2;
                    int fp = (best.Powder + 1) / 2;
                    int fm = (best.Mana + 1) / 2;
                    if (p.Materials[0] < fi || p.Materials[1] < fp || p.Materials[2] < fm) break;
                }
                else
                {
                    if (p.Materials[0] < best.Iron || p.Materials[1] < best.Powder || p.Materials[2] < best.Mana) break;
                }

                string err = sim.DoStartCraft(me, best.Id, bestFake);
                if (err == null)
                {
                    if (bestFake) _fakeStreak++;
                    else _fakeStreak = Math.Max(0, _fakeStreak - 1);
                }
                else break;
            }
        }

        // ─────────────────────────────────────────────
        // 掛單與定價
        // ─────────────────────────────────────────────
        private void ListOrders(MatchSim sim, PlayerState p, int me, int openOrders)
        {
            if (openOrders >= 6) return;

            // 收集可賣的倉庫貨
            List<Item> sellable = new List<Item>(12);
            for (int i = 0; i < p.Items.Count; i++)
            {
                Item it = p.Items[i];
                if (it.Owner != me) continue;
                if (it.InArsenal) continue;
                if (sim.IsItemBusy(it.Id)) continue;
                // 已經掛過的就跳過（靠字典）
                if (_myOrderListedAt.ContainsKey(it.Id)) continue;
                sellable.Add(it);
            }

            if (sellable.Count == 0) return;

            // 依戰力排序，先掛好貨
            sellable.Sort(delegate (Item a, Item b)
            {
                Blueprint bpa = Blueprints.Get(a.BlueprintId);
                Blueprint bpb = Blueprints.Get(b.BlueprintId);
                double sa = bpa != null ? bpa.PowerMul : 0;
                double sb = bpb != null ? bpb.PowerMul : 0;
                if (sa > sb) return -1;
                if (sa < sb) return 1;
                return 0;
            });

            int listed = 0;
            for (int i = 0; i < sellable.Count && openOrders + listed < 6; i++)
            {
                Item it = sellable[i];
                Blueprint bp = Blueprints.Get(it.BlueprintId);
                if (bp == null) continue;

                // 決定賣給哪邊
                Faction target = ChooseFaction(sim, p, me, bp, it.Fake);
                if (p.IsBlacklisted(target, sim.T))
                {
                    // 換另一邊
                    target = target == Faction.Red ? Faction.Blue : Faction.Red;
                    if (p.IsBlacklisted(target, sim.T)) continue;
                }

                // 被包場就跳過該國
                if (sim.ExclActive(target) && sim.AuctionOf(target) == null)
                {
                    // 包場中且不是自己，跳過
                    continue;
                }

                double distress = sim.Distress(target);
                int ceiling;
                bool isUrgent = (sim.UrgentBp[(int)target] == bp.Id);
                if (isUrgent)
                    ceiling = Balance.UrgentCeilingPrice(bp, distress);
                else
                    ceiling = Balance.CeilingPrice(bp, distress);

                if (ceiling <= 0) continue;

                // 定價：急需時貼近上限，一般時 88%~96%
                int price;
                if (isUrgent)
                    price = (int)(ceiling * 0.97);
                else
                    price = (int)(ceiling * 0.92);

                // 假貨稍微降一點避免太快被抓
                if (it.Fake) price = (int)(price * 0.94);

                if (price < bp.Price / 2) price = bp.Price / 2; // 保底
                if (price > ceiling) price = ceiling;

                string err = sim.DoListOrder(me, it.Id, target, price);
                if (err == null)
                {
                    _myOrderListedAt[it.Id] = sim.T;
                    _myOrderPrice[it.Id] = price;
                    _myOrderFaction[it.Id] = (int)target;
                    listed++;
                }
            }
        }

        private Faction ChooseFaction(MatchSim sim, PlayerState p, int me, Blueprint bp, bool isFake)
        {
            // 優先賣給急需的一方
            if (sim.UrgentBp[0] == bp.Id && !p.IsBlacklisted(Faction.Red, sim.T))
                return Faction.Red;
            if (sim.UrgentBp[1] == bp.Id && !p.IsBlacklisted(Faction.Blue, sim.T))
                return Faction.Blue;

            // 有明確偏好就跟偏好
            if (_preferredFaction == 0 && !p.IsBlacklisted(Faction.Red, sim.T))
                return Faction.Red;
            if (_preferredFaction == 1 && !p.IsBlacklisted(Faction.Blue, sim.T))
                return Faction.Blue;

            // 兩邊都可時，賣給目前較弱（Distress 高）的一方，換高價
            double dRed = sim.Distress(Faction.Red);
            double dBlue = sim.Distress(Faction.Blue);
            if (dRed > dBlue + 0.08) return Faction.Red;
            if (dBlue > dRed + 0.08) return Faction.Blue;

            // 預設賣給自己出貨較少的一方，平衡債券上限
            if (p.Volume[0] <= p.Volume[1]) return Faction.Red;
            return Faction.Blue;
        }

        // ─────────────────────────────────────────────
        // 撤單與重掛
        // ─────────────────────────────────────────────
        private void ManageOrders(MatchSim sim, PlayerState p, int me, int openOrders)
        {
            // 先清掉字典裡已經不存在的訂單
            List<int> toRemove = new List<int>(8);
            foreach (var kv in _myOrderListedAt)
            {
                int itemId = kv.Key;
                bool stillMine = false;
                for (int i = 0; i < sim.Orders.Count; i++)
                {
                    Order o = sim.Orders[i];
                    if (o.Seller == me && o.ItemId == itemId)
                    {
                        stillMine = true;
                        break;
                    }
                }
                if (!stillMine) toRemove.Add(itemId);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                _myOrderListedAt.Remove(toRemove[i]);
                _myOrderPrice.Remove(toRemove[i]);
                _myOrderFaction.Remove(toRemove[i]);
            }

            // 檢查滯銷：掛超過 12 秒還沒成交，或急需結束、上限上升
            List<Order> myOrders = new List<Order>(8);
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o.Seller == me) myOrders.Add(o);
            }

            for (int i = 0; i < myOrders.Count; i++)
            {
                Order o = myOrders[i];
                double age = sim.T - o.ListedAt;
                Blueprint bp = Blueprints.Get(o.BlueprintId);
                if (bp == null) continue;

                Faction f = o.Target;
                double distress = sim.Distress(f);
                bool isUrgent = (sim.UrgentBp[(int)f] == bp.Id);
                int newCeiling = isUrgent
                    ? Balance.UrgentCeilingPrice(bp, distress)
                    : Balance.CeilingPrice(bp, distress);

                bool shouldCancel = false;

                // 滯銷
                if (age > 14.0) shouldCancel = true;
                // 急需結束且掛很久
                if (!isUrgent && age > 9.0) shouldCancel = true;
                // 上限明顯上升，可以重掛更高價
                if (newCeiling > o.Price + 40 && age > 4.0) shouldCancel = true;
                // 被黑名單
                if (p.IsBlacklisted(f, sim.T)) shouldCancel = true;

                if (shouldCancel)
                {
                    string err = sim.DoCancelOrder(me, o.Id);
                    if (err == null)
                    {
                        _myOrderListedAt.Remove(o.ItemId);
                        _myOrderPrice.Remove(o.ItemId);
                        _myOrderFaction.Remove(o.ItemId);
                    }
                }
            }
        }

        // ─────────────────────────────────────────────
        // 債券
        // ─────────────────────────────────────────────
        private void ManageBonds(MatchSim sim, PlayerState p, int me)
        {
            // 只在中後期開始認真買
            if (sim.T < 150.0) return;

            // 判斷勝方傾向
            double redHpR = sim.HpMax[0] > 0 ? sim.Hp[0] / sim.HpMax[0] : 0.5;
            double blueHpR = sim.HpMax[1] > 0 ? sim.Hp[1] / sim.HpMax[1] : 0.5;
            double z = sim.Z;

            Faction prefer;
            if (redHpR > blueHpR + 0.12 || z > 62.0) prefer = Faction.Red;
            else if (blueHpR > redHpR + 0.12 || z < 38.0) prefer = Faction.Blue;
            else
            {
                // 平手時跟自己出貨多的一邊
                prefer = p.Volume[0] >= p.Volume[1] ? Faction.Red : Faction.Blue;
            }

            int cap = p.BondCap(prefer);
            int have = p.Bonds[(int)prefer];
            if (have >= cap) return;

            int price = sim.BondPrice(prefer);
            if (price <= 0 || price > 780) return; // 太貴不追

            // 保留現金
            int budget = p.Cash - _cashReserveTarget - 200;
            if (budget < price) return;

            int canBuy = budget / price;
            int room = cap - have;
            if (canBuy > room) canBuy = room;
            if (canBuy > 3) canBuy = 3; // 分批
            if (canBuy <= 0) return;

            // 後期可以多買
            if (sim.T > 420.0 && canBuy < room && budget > price * 2)
                canBuy = Math.Min(room, canBuy + 1);

            sim.DoBuyBond(me, prefer, canBuy);

            // 偶爾把弱勢債券賣掉換現金（僅在明顯劣勢）
            Faction other = prefer == Faction.Red ? Faction.Blue : Faction.Red;
            int otherHave = p.Bonds[(int)other];
            if (otherHave > 0)
            {
                double otherHpR = other == Faction.Red ? redHpR : blueHpR;
                if (otherHpR < 0.28 && sim.T > 300.0)
                {
                    int sellAmt = otherHave > 2 ? 2 : otherHave;
                    sim.DoSellBond(me, other, sellAmt);
                }
            }
        }

        // ─────────────────────────────────────────────
        // 戰爭市場
        // ─────────────────────────────────────────────
        private void ManageWarMarket(MatchSim sim, PlayerState p, int me)
        {
            if (sim.WarMarketLocked) return;
            if (p.Cash < _cashReserveTarget + 150) return;

            // 注資：優先幫自己偏好的一方
            if (sim.T >= _nextFundReady)
            {
                Faction f = _preferredFaction >= 0 ? (Faction)_preferredFaction
                    : (p.Volume[0] >= p.Volume[1] ? Faction.Red : Faction.Blue);

                // 優先軍餉(0)或徵兵(2)
                int item = 0;
                if (sim.FundActive(f, 0) && sim.FundRemaining(f, 0) < 8.0) item = 2;
                else if (!sim.FundActive(f, 0)) item = 0;
                else item = 2;

                int cost = sim.FundCostFor(f, item);
                if (cost > 0 && cost < p.Cash - _cashReserveTarget && cost < 350)
                {
                    string err = sim.DoFundWar(me, f, item);
                    if (err == null) _nextFundReady = sim.T + 21.0;
                }
            }

            // 破壞：打弱勢或打自己債券少的一方
            if (sim.T >= _nextWarSabReady && p.Cash > _cashReserveTarget + 280)
            {
                Faction target = Faction.Red;
                if (sim.Hp[0] / Math.Max(1.0, sim.HpMax[0]) > sim.Hp[1] / Math.Max(1.0, sim.HpMax[1]))
                    target = Faction.Blue; // 打血多的

                // 優先斷糧或炸庫存
                int wItem = 0;
                if (sim.WSabActive(target, 0)) wItem = 1;

                string err = sim.DoWarSabotage(me, wItem, target);
                if (err == null) _nextWarSabReady = sim.T + 36.0;
            }

            // 包場：只在有拍賣且現金充足、且該國是自己主力時
            if (sim.T >= _nextExclReady)
            {
                for (int fi = 0; fi < 2; fi++)
                {
                    Faction f = (Faction)fi;
                    ExclAuction auc = sim.AuctionOf(f);
                    if (auc == null) continue;

                    // 只搶自己出貨多的一方
                    if (p.Volume[fi] < p.Volume[1 - fi] && _preferredFaction != fi) continue;

                    int myBid = sim.MyExclBid(me, f);
                    int minBid = 120;
                    if (myBid > 0) minBid = myBid + 30;
                    if (minBid > 400) continue;
                    if (p.Cash < minBid + _cashReserveTarget) continue;

                    string err = sim.DoBidExclusive(me, f, minBid);
                    if (err == null) _nextExclReady = sim.T + 15.0;
                    break;
                }
            }
        }

        // ─────────────────────────────────────────────
        // 暗算
        // ─────────────────────────────────────────────
        private void MaybeSabotage(MatchSim sim, PlayerState p, int me)
        {
            if (sim.T < _nextSabReady) return;
            if (p.Cash < _cashReserveTarget + 120) return;

            // 找一個看起來有威脅的對手（現金高或出貨多）
            int bestTarget = -1;
            int bestScore = -1;
            for (int i = 0; i < sim.Players.Count; i++)
            {
                PlayerState other = sim.Players[i];
                if (other == null) continue;
                // 假設 PlayerState 有 Id，若無則用索引
                // 這裡用簡單的現金 + 出貨量作為威脅指標
                int score = other.Cash / 50 + other.Volume[0] + other.Volume[1];
                if (score > bestScore)
                {
                    bestScore = score;
                    bestTarget = i; // 用索引當 id 近似，實際環境 PlayerState 應有 Id
                }
            }

            // 如果 API 需要真正的 playerId，這裡保守只對前幾個非自己的玩家
            // 為避免錯誤，我們用簡單迴圈找非自己的第一個
            int targetId = -1;
            for (int i = 0; i < sim.Players.Count; i++)
            {
                if (i == me) continue;
                targetId = i;
                break;
            }
            if (targetId < 0) return;

            // 技能：優先商業間諜看債券，其次謠言，最後查假貨
            int skill = 1; // 商業間諜 60G
            if (p.Cash > 1500 && sim.T > 300.0) skill = 2; // 謠言
            if (p.Cash < 900) skill = 1;

            Faction f = _preferredFaction >= 0 ? (Faction)_preferredFaction : Faction.Red;
            string err = sim.DoSabotage(me, skill, targetId, f);
            if (err == null) _nextSabReady = sim.T + 46.0;
        }

        // ─────────────────────────────────────────────
        // 工具方法
        // ─────────────────────────────────────────────
        private int CountActiveCrafts(PlayerState p)
        {
            int n = 0;
            for (int i = 0; i < p.Crafts.Count; i++)
            {
                if (p.Crafts[i] != null) n++;
            }
            return n;
        }

        private int CountMyOpenOrders(MatchSim sim, int me)
        {
            int n = 0;
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                if (sim.Orders[i].Seller == me) n++;
            }
            return n;
        }
    }
}