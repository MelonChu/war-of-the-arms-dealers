using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private const double MatchDuration = 600.0;
        private const double FastTickInterval = 0.6;
        private const double MainTickInterval = 1.0;
        private const double SampleInterval = 2.0;
        private const int MaxActiveOrders = 6;
        private const int HistoryCapacity = 20;

        private const double FundCooldown = 20.5;
        private const double WSabCooldown = 35.5;
        private const double WarLockSafeTime = 568.5;

        private double _lastFastTick = -100.0;
        private double _lastMainTick = -100.0;
        private double _lastSampleTime = -100.0;
        private double _lastSuspicionDecayTime = 0.0;

        private double _lastFundTime = -100.0;
        private double _lastWSabTime = -100.0;
        private double _lastFakeCraftTime = -100.0;
        private double _fakePauseUntil = -1.0;
        private int _minWSabCash = 950;

        private int _preferredWinner = -1;
        private int _lastSealedBidEventId = -1;

        private readonly double[] _histT = new double[HistoryCapacity];
        private readonly double[] _histHpDiff = new double[HistoryCapacity];
        private readonly double[] _histZ = new double[HistoryCapacity];
        private int _histCount = 0;
        private int _histHead = 0;

        private readonly double[] _estSuspicion = new double[2];
        private readonly bool[] _wasBlacklisted = new bool[2];
        private readonly HashSet<int> _countedSoldFakes = new HashSet<int>();
        private readonly Dictionary<int, int> _itemListedFaction = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _repriceCount = new Dictionary<int, int>();

        private struct CraftCandidate
        {
            public bool Valid;
            public int BlueprintId;
            public bool Fake;
            public double Score;
            public int NeedIron;
            public int NeedPowder;
            public int NeedMana;
            public int MissingIron;
            public int MissingPowder;
            public int MissingMana;
            public int BuyCost;
        }

        private struct FreeItemEntry
        {
            public Item Item;
            public Blueprint Bp;
            public double Priority;
        }

        public void Tick(MatchSim sim, int me)
        {
            if (sim == null || !sim.Running)
            {
                return;
            }

            PlayerState p = sim.P(me);
            if (p == null)
            {
                return;
            }

            double now = sim.T;
            if (now < _lastFastTick - 1.0)
            {
                ResetState();
            }

            bool runFast = (now - _lastFastTick >= FastTickInterval) || (_lastFastTick < 0.0);
            bool runMain = (now - _lastMainTick >= MainTickInterval) || (_lastMainTick < 0.0);
            if (!runFast && !runMain)
            {
                return;
            }

            UpdateSuspicionAndBlacklist(sim, p, me, now);

            if (runFast)
            {
                _lastFastTick = now;
                double fastProbRed = EstimateRedWinProb(sim);
                UpdatePreferredWinner(sim, p, fastProbRed);
                HandleSealedBid(sim, p, me);
            }

            if (!runMain)
            {
                return;
            }

            _lastMainTick = now;

            RecordWarSample(sim, now);
            double probRed = EstimateRedWinProb(sim);
            UpdatePreferredWinner(sim, p, probRed);
            double remTime = EstimateRemainingTime(sim);
            bool endgameCashPriority = (remTime <= 45.0) || IsKnockoutImminent(sim);

            // 1. Cancel stale, overpriced, locked-out, or misrouted orders
            ManageExistingOrders(sim, p, me, probRed, remTime);

            // 2. Re-check sealed bid after freeing any orders
            HandleSealedBid(sim, p, me);

            // 3. List free warehouse items with competitive PowerMul/Price pricing
            ListWarehouseItems(sim, p, me, probRed, remTime);

            // 4. In endgame, prioritize locking in winning bonds before spending cash on materials
            if (endgameCashPriority)
            {
                ManageBondsAndWarMarket(sim, p, me, probRed, remTime);
            }

            // 5. Fill idle crafting slots (choosing real vs controlled fake)
            FillCraftingSlots(sim, p, me, probRed, remTime, endgameCashPriority);

            // 6. Opportunistic cheap material stockpiling & phase-transition pre-buying
            BuyOpportunisticMaterials(sim, p, me, remTime, endgameCashPriority);

            // 7. Bonds & War Market (normal / midgame ordering after production)
            if (!endgameCashPriority)
            {
                ManageBondsAndWarMarket(sim, p, me, probRed, remTime);
            }
        }

        private void ResetState()
        {
            _lastFastTick = -100.0;
            _lastMainTick = -100.0;
            _lastSampleTime = -100.0;
            _lastSuspicionDecayTime = 0.0;
            _lastFundTime = -100.0;
            _lastWSabTime = -100.0;
            _lastFakeCraftTime = -100.0;
            _fakePauseUntil = -1.0;
            _minWSabCash = 950;
            _preferredWinner = -1;
            _lastSealedBidEventId = -1;
            _histCount = 0;
            _histHead = 0;
            _estSuspicion[0] = 0.0;
            _estSuspicion[1] = 0.0;
            _wasBlacklisted[0] = false;
            _wasBlacklisted[1] = false;
            _countedSoldFakes.Clear();
            _itemListedFaction.Clear();
            _repriceCount.Clear();
        }

        // =========================================================================
        // Suspicion & Telemetry Tracking
        // =========================================================================

        private void UpdateSuspicionAndBlacklist(MatchSim sim, PlayerState p, int me, double now)
        {
            double dt = now - _lastSuspicionDecayTime;
            if (dt > 0.0)
            {
                _estSuspicion[0] = Math.Max(0.0, _estSuspicion[0] - 0.015 * dt);
                _estSuspicion[1] = Math.Max(0.0, _estSuspicion[1] - 0.015 * dt);
                _lastSuspicionDecayTime = now;
            }

            for (int f = 0; f < 2; f++)
            {
                bool bl = p.IsBlacklisted((Faction)f, now);
                if (bl && !_wasBlacklisted[f])
                {
                    if (_estSuspicion[f] < 3.5)
                    {
                        _estSuspicion[f] = 3.5;
                    }
                    _fakePauseUntil = Math.Max(_fakePauseUntil, now + 75.0);
                }
                _wasBlacklisted[f] = bl;
            }

            if (p.Items != null)
            {
                for (int i = 0; i < p.Items.Count; i++)
                {
                    Item item = p.Items[i];
                    if (item == null || !item.Fake)
                    {
                        continue;
                    }
                    bool sold = item.InArsenal || (item.Owner != me);
                    if (sold && !_countedSoldFakes.Contains(item.Id))
                    {
                        _countedSoldFakes.Add(item.Id);
                        int targetFaction;
                        if (_itemListedFaction.TryGetValue(item.Id, out targetFaction) && (targetFaction == 0 || targetFaction == 1))
                        {
                            _estSuspicion[targetFaction] += 1.0;
                            _estSuspicion[1 - targetFaction] += 0.35;
                        }
                        else
                        {
                            _estSuspicion[0] += 0.7;
                            _estSuspicion[1] += 0.7;
                        }
                    }
                }
            }
        }

        private void RecordWarSample(MatchSim sim, double now)
        {
            if (now - _lastSampleTime < SampleInterval && _histCount > 0)
            {
                return;
            }
            _lastSampleTime = now;

            double hpRed = GetHpRatio(sim, 0);
            double hpBlue = GetHpRatio(sim, 1);

            _histT[_histHead] = now;
            _histHpDiff[_histHead] = hpRed - hpBlue;
            _histZ[_histHead] = sim.Z;
            _histHead = (_histHead + 1) % HistoryCapacity;
            if (_histCount < HistoryCapacity)
            {
                _histCount++;
            }
        }

        private double GetHpRatio(MatchSim sim, int f)
        {
            if (sim.Hp == null || sim.HpMax == null || sim.Hp.Length <= f || sim.HpMax.Length <= f)
            {
                return 1.0;
            }
            double maxHp = sim.HpMax[f];
            if (maxHp <= 0.0)
            {
                return 1.0;
            }
            return Clamp(sim.Hp[f] / maxHp, 0.0, 1.0);
        }

        private double EstimateRedWinProb(MatchSim sim)
        {
            double hpRed = GetHpRatio(sim, 0);
            double hpBlue = GetHpRatio(sim, 1);
            double hpDiff = hpRed - hpBlue;

            // Z: 0 = Blue gate (Red winning), 100 = Red gate (Blue winning)
            double zAdvRed = Clamp((50.0 - sim.Z) / 50.0, -1.0, 1.0);

            double hpTrendRed = 0.0;
            double zTrendRed = 0.0;
            if (_histCount >= 3)
            {
                int oldestIdx = (_histCount < HistoryCapacity) ? 0 : _histHead;
                double dt = sim.T - _histT[oldestIdx];
                if (dt >= 4.0)
                {
                    hpTrendRed = (hpDiff - _histHpDiff[oldestIdx]) / dt;
                    zTrendRed = (_histZ[oldestIdx] - sim.Z) / dt;
                }
            }

            double progress = Clamp(sim.T / MatchDuration, 0.0, 1.0);
            double score = hpDiff * (3.2 + 5.2 * progress * progress)
                         + zAdvRed * (1.2 + 0.8 * progress)
                         + Clamp(hpTrendRed * 45.0, -1.5, 1.5)
                         + Clamp(zTrendRed * 0.55, -1.2, 1.2);

            // Knockout proximity boost
            if (hpBlue < 0.16 && hpRed > hpBlue + 0.14 && sim.Z < 30.0)
            {
                score += 1.8;
            }
            else if (hpRed < 0.16 && hpBlue > hpRed + 0.14 && sim.Z > 70.0)
            {
                score -= 1.8;
            }

            double modelProb = 1.0 / (1.0 + Math.Exp(-Clamp(score, -10.0, 10.0)));

            // Always use true BondPrice (never BondPriceShown which can be spoofed by rumors)
            int bpRed = sim.BondPrice(Faction.Red);
            int bpBlue = sim.BondPrice(Faction.Blue);
            double marketProb = (bpRed + bpBlue > 0) ? ((double)bpRed / (bpRed + bpBlue)) : 0.5;

            double blended = 0.65 * modelProb + 0.35 * marketProb;
            return Clamp(blended, 0.02, 0.98);
        }

        private void UpdatePreferredWinner(MatchSim sim, PlayerState p, double probRed)
        {
            double probBlue = 1.0 - probRed;
            int redBonds = (p.Bonds != null && p.Bonds.Length > 0) ? p.Bonds[0] : 0;
            int blueBonds = (p.Bonds != null && p.Bonds.Length > 1) ? p.Bonds[1] : 0;

            if (sim.T < 140.0)
            {
                if (probRed >= 0.72)
                {
                    _preferredWinner = 0;
                }
                else if (probBlue >= 0.72)
                {
                    _preferredWinner = 1;
                }
                else
                {
                    _preferredWinner = -1;
                }
                return;
            }

            // Hysteresis when we already have bond exposure on a side
            double redThreshold = (redBonds > blueBonds) ? 0.52 : 0.58;
            double blueThreshold = (blueBonds > redBonds) ? 0.52 : 0.58;

            if (probRed >= redThreshold && probRed >= probBlue)
            {
                _preferredWinner = 0;
            }
            else if (probBlue >= blueThreshold && probBlue > probRed)
            {
                _preferredWinner = 1;
            }
            else if (sim.T >= 320.0)
            {
                // Commit to stronger side (or vested side if nearly tied)
                if (redBonds > blueBonds && probRed >= 0.48)
                {
                    _preferredWinner = 0;
                }
                else if (blueBonds > redBonds && probBlue >= 0.48)
                {
                    _preferredWinner = 1;
                }
                else
                {
                    _preferredWinner = (probRed >= 0.5) ? 0 : 1;
                }
            }
        }

        private double EstimateRemainingTime(MatchSim sim)
        {
            double clockRem = Math.Max(0.0, MatchDuration - sim.T);
            double minHp = Math.Min(GetHpRatio(sim, 0), GetHpRatio(sim, 1));
            if (minHp <= 0.05)
            {
                return Math.Min(clockRem, 12.0);
            }
            if (minHp <= 0.15)
            {
                return Math.Min(clockRem, 30.0);
            }
            if (minHp <= 0.25)
            {
                return Math.Min(clockRem, 55.0);
            }
            return clockRem;
        }

        private bool IsKnockoutImminent(MatchSim sim)
        {
            double hpRed = GetHpRatio(sim, 0);
            double hpBlue = GetHpRatio(sim, 1);
            return (hpRed < 0.18 && sim.Z > 68.0) || (hpBlue < 0.18 && sim.Z < 32.0);
        }

        // =========================================================================
        // Decision Point 4: Cancel & Re-list Stale / Overpriced Orders
        // =========================================================================

        private void ManageExistingOrders(MatchSim sim, PlayerState p, int me, double probRed, double remTime)
        {
            if (sim.Orders == null || sim.Orders.Count == 0)
            {
                return;
            }

            List<Order> myOrders = new List<Order>();
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o != null && o.Seller == me)
                {
                    myOrders.Add(o);
                }
            }

            for (int i = 0; i < myOrders.Count; i++)
            {
                if (!sim.Running)
                {
                    return;
                }

                Order o = myOrders[i];
                Blueprint bp = Blueprints.Get(o.BlueprintId);
                if (bp == null)
                {
                    continue;
                }

                int f = (int)o.Target;
                int otherF = 1 - f;
                double age = sim.T - o.ListedAt;
                int curCeiling = GetCeilingPrice(sim, bp, o.Target);

                bool shouldCancel = false;
                bool isStale = false;

                // 1. Price exceeds current ceiling -> will NEVER sell
                if (curCeiling <= 0 || o.Price > curCeiling)
                {
                    shouldCancel = true;
                }
                // 2. Target blacklisted or locked out by exclusive
                else if (p.IsBlacklisted(o.Target, sim.T) || sim.ExclActive(o.Target))
                {
                    shouldCancel = true;
                }
                // 3. Ceiling jumped significantly (e.g. became Urgent or Distress spiked)
                else if (age >= 2.0 && curCeiling > (int)(o.Price * 1.12) && curCeiling - o.Price >= 20)
                {
                    shouldCancel = true;
                }
                // 4. Other faction became Urgent for this blueprint and is eligible
                else if (age >= 2.0 && IsFactionEligibleForOrder(sim, p, (Faction)otherF))
                {
                    Item item = sim.FindItem(me, o.ItemId);
                    bool isFake = (item != null && item.Fake);
                    bool allowOther = !isFake || (otherF != _preferredWinner);
                    if (allowOther && IsUrgent(sim, bp.Id, (Faction)otherF))
                    {
                        int otherCeiling = GetCeilingPrice(sim, bp, (Faction)otherF);
                        if (otherCeiling > (int)(o.Price * 1.15) && otherCeiling - o.Price >= 25)
                        {
                            shouldCancel = true;
                        }
                    }
                }

                // 5. Stale / slow-moving detection (wave budget exceeded or undercut by competitors)
                if (!shouldCancel)
                {
                    double staleThreshold = (remTime <= 55.0) ? 5.5 : 11.5;
                    if (age >= staleThreshold)
                    {
                        shouldCancel = true;
                        isStale = true;
                    }
                }

                if (shouldCancel)
                {
                    string err = sim.DoCancelOrder(me, o.Id);
                    if (err == null && isStale)
                    {
                        int prevCount;
                        _repriceCount.TryGetValue(o.ItemId, out prevCount);
                        _repriceCount[o.ItemId] = Math.Min(prevCount + 1, 8);
                    }
                }
            }
        }

        // =========================================================================
        // Sealed Bid Urgent Orders
        // =========================================================================

        private void HandleSealedBid(MatchSim sim, PlayerState p, int me)
        {
            SealedBid bid = sim.Bid;
            if (bid == null || !bid.Active)
            {
                return;
            }
            if (bid.EventId == _lastSealedBidEventId)
            {
                return;
            }
            if (bid.EndTime - sim.T < 0.4)
            {
                return;
            }
            if (bid.Quantity <= 0 || bid.MaxBudget <= 0)
            {
                return;
            }
            if (p.IsBlacklisted(bid.Target, sim.T))
            {
                return;
            }

            Blueprint bp = Blueprints.Get(bid.BlueprintId);
            if (bp == null)
            {
                return;
            }

            int targetF = (int)bid.Target;
            bool allowFake = (targetF != _preferredWinner) && CanSafelySellFakeTo(sim, p, targetF);

            List<Item> freeReal = new List<Item>();
            List<Item> freeFake = new List<Item>();
            List<Order> cancelableOrders = new List<Order>();

            if (p.Items != null)
            {
                for (int i = 0; i < p.Items.Count; i++)
                {
                    Item it = p.Items[i];
                    if (it == null || it.Owner != me || it.InArsenal || it.BlueprintId != bid.BlueprintId)
                    {
                        continue;
                    }
                    if (!sim.IsItemBusy(it.Id))
                    {
                        if (!it.Fake)
                        {
                            freeReal.Add(it);
                        }
                        else if (allowFake)
                        {
                            freeFake.Add(it);
                        }
                    }
                }
            }

            // Check if we can pull additional matching items from our own open orders
            if (freeReal.Count + freeFake.Count < bid.Quantity && sim.Orders != null)
            {
                for (int i = 0; i < sim.Orders.Count; i++)
                {
                    Order o = sim.Orders[i];
                    if (o == null || o.Seller != me || o.BlueprintId != bid.BlueprintId)
                    {
                        continue;
                    }
                    Item it = sim.FindItem(me, o.ItemId);
                    if (it == null || it.Owner != me || it.InArsenal)
                    {
                        continue;
                    }
                    if (!it.Fake || allowFake)
                    {
                        cancelableOrders.Add(o);
                    }
                }
            }

            int totalAvailable = freeReal.Count + freeFake.Count + cancelableOrders.Count;
            if (totalAvailable < bid.Quantity)
            {
                return;
            }

            // Evaluate bid price (lowest price wins, capped at bid.MaxBudget)
            int estUnitMatCost = EstimateCurrentBlueprintMatCost(sim, bp, false);
            int minProfitableTotal = (int)Math.Ceiling(estUnitMatCost * bid.Quantity * 1.12);
            if (minProfitableTotal >= bid.MaxBudget)
            {
                return;
            }

            // Sharper bid if targeting our preferred winner (boosts their army + our BondCap)
            double bidFactor = (targetF == _preferredWinner) ? 0.74 : 0.79;
            if (freeReal.Count + freeFake.Count >= bid.Quantity + 1)
            {
                bidFactor -= 0.05;
            }

            int bidPrice = (int)Math.Floor(bid.MaxBudget * bidFactor);
            if (bidPrice < minProfitableTotal)
            {
                bidPrice = minProfitableTotal;
            }
            bidPrice = ClampInt(bidPrice, 1, bid.MaxBudget);

            // Cancel own orders only if needed to assemble full quantity
            int needToCancel = bid.Quantity - (freeReal.Count + freeFake.Count);
            if (needToCancel > 0)
            {
                for (int i = 0; i < cancelableOrders.Count && needToCancel > 0; i++)
                {
                    Order o = cancelableOrders[i];
                    string cancelErr = sim.DoCancelOrder(me, o.Id);
                    if (cancelErr == null)
                    {
                        Item it = sim.FindItem(me, o.ItemId);
                        if (it != null && it.Owner == me && !it.InArsenal && !sim.IsItemBusy(it.Id))
                        {
                            if (!it.Fake)
                            {
                                freeReal.Add(it);
                            }
                            else
                            {
                                freeFake.Add(it);
                            }
                            needToCancel--;
                        }
                    }
                }
            }

            if (freeReal.Count + freeFake.Count < bid.Quantity)
            {
                return;
            }

            int[] selectedIds = new int[bid.Quantity];
            int idx = 0;
            for (int i = 0; i < freeReal.Count && idx < bid.Quantity; i++)
            {
                selectedIds[idx++] = freeReal[i].Id;
            }
            for (int i = 0; i < freeFake.Count && idx < bid.Quantity; i++)
            {
                selectedIds[idx++] = freeFake[i].Id;
            }

            if (idx != bid.Quantity)
            {
                return;
            }

            // Final verification before calling DoSubmitSealedBid
            for (int i = 0; i < selectedIds.Length; i++)
            {
                if (sim.IsItemBusy(selectedIds[i]))
                {
                    return;
                }
            }

            string err = sim.DoSubmitSealedBid(me, bid.EventId, selectedIds, bidPrice);
            if (err == null)
            {
                _lastSealedBidEventId = bid.EventId;
                for (int i = 0; i < selectedIds.Length; i++)
                {
                    _itemListedFaction[selectedIds[i]] = targetF;
                }
            }
        }

        // =========================================================================
        // Decision Point 3: Listing & Competitive Pricing
        // =========================================================================

        private void ListWarehouseItems(MatchSim sim, PlayerState p, int me, double probRed, double remTime)
        {
            if (p.Items == null || p.Items.Count == 0)
            {
                return;
            }

            int activeOrders = CountMyActiveOrders(sim, me);
            if (activeOrders >= MaxActiveOrders)
            {
                return;
            }

            List<FreeItemEntry> candidates = new List<FreeItemEntry>();
            for (int i = 0; i < p.Items.Count; i++)
            {
                Item it = p.Items[i];
                if (it == null || it.Owner != me || it.InArsenal || sim.IsItemBusy(it.Id))
                {
                    continue;
                }
                Blueprint bp = Blueprints.Get(it.BlueprintId);
                if (bp == null)
                {
                    continue;
                }

                double prio = (double)bp.Price;
                if (IsUrgent(sim, bp.Id, Faction.Red) || IsUrgent(sim, bp.Id, Faction.Blue))
                {
                    prio *= 1.35;
                }
                if (it.Fake)
                {
                    prio *= 1.1;
                }

                FreeItemEntry entry;
                entry.Item = it;
                entry.Bp = bp;
                entry.Priority = prio;
                candidates.Add(entry);
            }

            if (candidates.Count == 0)
            {
                return;
            }

            // Deterministic descending sort by Priority, then Item.Id
            candidates.Sort(CompareFreeItems);

            for (int i = 0; i < candidates.Count && activeOrders < MaxActiveOrders; i++)
            {
                if (!sim.Running)
                {
                    return;
                }

                Item it = candidates[i].Item;
                Blueprint bp = candidates[i].Bp;
                if (sim.IsItemBusy(it.Id))
                {
                    continue;
                }

                int bestFaction = -1;
                int bestPrice = 0;
                double bestScore = -1.0;

                for (int f = 0; f < 2; f++)
                {
                    Faction fac = (Faction)f;
                    if (!IsFactionEligibleForOrder(sim, p, fac))
                    {
                        continue;
                    }

                    // Fake routing: NEVER sell fake weapons to our chosen winning faction
                    if (it.Fake && _preferredWinner == f)
                    {
                        continue;
                    }

                    int price = ComputeCompetitivePrice(sim, me, it, bp, fac, remTime);
                    if (price <= 0)
                    {
                        continue;
                    }

                    double score = (double)price;
                    if (IsUrgent(sim, bp.Id, fac))
                    {
                        score *= 1.06;
                    }

                    // Strategic alignment bonus for real weapons -> preferred winner
                    if (!it.Fake && _preferredWinner == f)
                    {
                        double winnerProb = (f == 0) ? probRed : (1.0 - probRed);
                        // Boost stronger if war isn't already locked up, or if we need BondCap
                        double alignBonus = (winnerProb < 0.88) ? 1.22 : 1.08;
                        int myBonds = (p.Bonds != null && p.Bonds.Length > f) ? p.Bonds[f] : 0;
                        if (myBonds >= p.BondCap(f) && (double)p.Cash >= sim.BondPrice(fac) + 250.0)
                        {
                            alignBonus += 0.16;
                        }
                        score *= alignBonus;
                    }
                    else if (it.Fake && _preferredWinner >= 0 && f == (1 - _preferredWinner))
                    {
                        // Selling fakes to the enemy drains their procurement budget
                        score *= 1.30;
                    }

                    // Light penalty for crowded order book on this faction
                    int compCount = CountCompetitorOrders(sim, me, fac);
                    score /= (1.0 + 0.05 * compCount);

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFaction = f;
                        bestPrice = price;
                    }
                }

                if (bestFaction >= 0 && bestPrice > 0)
                {
                    Faction target = (Faction)bestFaction;
                    int finalCeiling = GetCeilingPrice(sim, bp, target);
                    int safePrice = ClampInt(bestPrice, 1, finalCeiling);
                    if (finalCeiling >= 1 && !p.IsBlacklisted(target, sim.T) && !sim.ExclActive(target))
                    {
                        string err = sim.DoListOrder(me, it.Id, target, safePrice);
                        if (err == null)
                        {
                            activeOrders++;
                            _itemListedFaction[it.Id] = bestFaction;
                        }
                    }
                }
            }
        }

        private int ComputeCompetitivePrice(MatchSim sim, int me, Item it, Blueprint bp, Faction target, double remTime)
        {
            int ceiling = GetCeilingPrice(sim, bp, target);
            if (ceiling <= 0)
            {
                return 0;
            }

            int repriceSteps;
            _repriceCount.TryGetValue(it.Id, out repriceSteps);

            // Step down on stale re-lists to clear wave budget / beat competition
            double mul = 1.0;
            for (int s = 0; s < repriceSteps; s++)
            {
                mul *= 0.92;
            }
            if (remTime <= 40.0)
            {
                mul *= 0.86;
            }
            else if (remTime <= 20.0)
            {
                mul *= 0.75;
            }

            int price = (int)Math.Floor(ceiling * mul);
            if (price < 1)
            {
                price = 1;
            }

            // Rule 2: Factions sort orders by PowerMul / Price descending
            double ourPower = (double)bp.PowerMul;
            double bestCompRatio = FindBestCompetitorRatio(sim, me, target);
            if (bestCompRatio > 0.0 && ourPower > 0.0)
            {
                double ourRatio = ourPower / price;
                if (ourRatio <= bestCompRatio)
                {
                    int undercutPrice = (int)Math.Floor(ourPower / bestCompRatio) - 1;
                    int estMatCost = EstimateCurrentBlueprintMatCost(sim, bp, it.Fake);

                    double minCeilingRatio = (remTime <= 40.0) ? 0.50 : ((repriceSteps > 0) ? 0.65 : 0.76);
                    double minCostMul = (remTime <= 40.0) ? 0.50 : ((repriceSteps > 0) ? 1.05 : 1.18);
                    int floorPrice = Math.Max((int)(ceiling * minCeilingRatio), (int)(estMatCost * minCostMul));
                    if (remTime <= 25.0)
                    {
                        floorPrice = Math.Max(1, (int)(ceiling * 0.42));
                    }

                    if (undercutPrice >= floorPrice && undercutPrice < price)
                    {
                        price = undercutPrice;
                    }
                }
            }

            return ClampInt(price, 1, ceiling);
        }

        private double FindBestCompetitorRatio(MatchSim sim, int me, Faction target)
        {
            if (sim.Orders == null)
            {
                return 0.0;
            }

            double bestRatio = 0.0;
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o == null || o.Seller == me || o.Target != target || o.Price <= 0)
                {
                    continue;
                }
                Blueprint bp = Blueprints.Get(o.BlueprintId);
                if (bp == null)
                {
                    continue;
                }
                int ceiling = GetCeilingPrice(sim, bp, target);
                if (o.Price > ceiling)
                {
                    continue; // Invalid competitor order above ceiling will never be bought
                }
                double ratio = (double)bp.PowerMul / o.Price;
                if (ratio > bestRatio)
                {
                    bestRatio = ratio;
                }
            }
            return bestRatio;
        }

        private int CountCompetitorOrders(MatchSim sim, int me, Faction target)
        {
            if (sim.Orders == null)
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o != null && o.Seller != me && o.Target == target)
                {
                    count++;
                }
            }
            return count;
        }

        // =========================================================================
        // Decision Points 1, 2 & 6: Production, Just-In-Time Buying & Controlled Fakes
        // =========================================================================

        private void FillCraftingSlots(MatchSim sim, PlayerState p, int me, double probRed, double remTime, bool endgameCashPriority)
        {
            if (p.Crafts == null)
            {
                return;
            }

            int phaseIdx = Balance.PhaseIndex(sim.CurPhase);
            int maxLoops = Math.Max(0, p.CraftSlots - p.Crafts.Count);

            for (int iter = 0; iter < maxLoops; iter++)
            {
                if (!sim.Running || p.Crafts.Count >= p.CraftSlots)
                {
                    break;
                }

                CraftCandidate best = SelectBestCraft(sim, p, me, phaseIdx, probRed, remTime, endgameCashPriority);
                if (!best.Valid)
                {
                    break;
                }

                // Buy missing materials safely one-by-one before starting craft
                if (best.MissingIron > 0 && !BuyMaterialSafe(sim, p, me, Mat.Iron, best.MissingIron))
                {
                    break;
                }
                if (best.MissingPowder > 0 && !BuyMaterialSafe(sim, p, me, Mat.Gunpowder, best.MissingPowder))
                {
                    break;
                }
                if (best.MissingMana > 0 && !BuyMaterialSafe(sim, p, me, Mat.Mana, best.MissingMana))
                {
                    break;
                }

                // Final strict pre-check before DoStartCraft
                if (p.Crafts.Count >= p.CraftSlots)
                {
                    break;
                }
                if (!Blueprints.Unlocked(best.BlueprintId, phaseIdx))
                {
                    break;
                }
                if (p.Materials[0] < best.NeedIron || p.Materials[1] < best.NeedPowder || p.Materials[2] < best.NeedMana)
                {
                    break;
                }

                string err = sim.DoStartCraft(me, best.BlueprintId, best.Fake);
                if (err != null)
                {
                    break;
                }

                if (best.Fake)
                {
                    _lastFakeCraftTime = sim.T;
                }
            }
        }

        private CraftCandidate SelectBestCraft(
            MatchSim sim,
            PlayerState p,
            int me,
            int phaseIdx,
            double probRed,
            double remTime,
            bool endgameCashPriority)
        {
            CraftCandidate best = default(CraftCandidate);
            best.Valid = false;
            best.Score = -1e9;

            double cash = p.Cash;
            int activeFakesInFlight = CountFakesInFlight(p, me);
            bool fakeGloballyAllowed = (sim.T >= _fakePauseUntil)
                                    && (sim.T >= 25.0)
                                    && (activeFakesInFlight < 1)
                                    && (sim.T - _lastFakeCraftTime >= ((_preferredWinner >= 0) ? 22.0 : 38.0));

            // Keep some cash reserve in endgame if we still have bond capacity to fill
            double craftCashBudget = cash;
            if (endgameCashPriority && _preferredWinner >= 0)
            {
                int w = _preferredWinner;
                int myBonds = (p.Bonds != null && p.Bonds.Length > w) ? p.Bonds[w] : 0;
                if (myBonds < p.BondCap(w))
                {
                    craftCashBudget = 0.0; // Only craft from already-owned materials in endgame
                }
            }

            foreach (Blueprint bp in Blueprints.All)
            {
                if (bp == null || !Blueprints.Unlocked(bp.Id, phaseIdx))
                {
                    continue;
                }

                // Evaluate Real (fakeMode = 0) and Fake (fakeMode = 1)
                for (int fakeMode = 0; fakeMode < 2; fakeMode++)
                {
                    bool fake = (fakeMode == 1);
                    if (fake)
                    {
                        if (!fakeGloballyAllowed)
                        {
                            continue;
                        }
                        if (!HasSafeFakeTarget(sim, p))
                        {
                            continue;
                        }
                    }

                    double craftTime = fake ? ((double)bp.CraftTime * 0.6) : (double)bp.CraftTime;
                    if (craftTime <= 0.1)
                    {
                        craftTime = 1.0;
                    }

                    // Must finish and have enough time to sell before match ends
                    if (craftTime + 11.0 > remTime)
                    {
                        continue;
                    }

                    int needIron = fake ? ((bp.Iron + 1) / 2) : bp.Iron;
                    int needPowder = fake ? ((bp.Powder + 1) / 2) : bp.Powder;
                    int needMana = fake ? ((bp.Mana + 1) / 2) : bp.Mana;

                    int missIron = Math.Max(0, needIron - p.Materials[0]);
                    int missPowder = Math.Max(0, needPowder - p.Materials[1]);
                    int missMana = Math.Max(0, needMana - p.Materials[2]);

                    int buyIron = CalcSafeBatchMatCost(sim, Mat.Iron, missIron);
                    int buyPowder = CalcSafeBatchMatCost(sim, Mat.Gunpowder, missPowder);
                    int buyMana = CalcSafeBatchMatCost(sim, Mat.Mana, missMana);

                    if (buyIron == int.MaxValue || buyPowder == int.MaxValue || buyMana == int.MaxValue)
                    {
                        continue;
                    }

                    int totalBuyCost = buyIron + buyPowder + buyMana;
                    if ((double)totalBuyCost > craftCashBudget)
                    {
                        continue;
                    }

                    // Opportunity cost of owned materials (slightly discounted so we turn stock into cash)
                    double ownedMatCost = 0.88 * (
                        (needIron - missIron) * sim.MaterialPrice(Mat.Iron)
                      + (needPowder - missPowder) * sim.MaterialPrice(Mat.Gunpowder)
                      + (needMana - missMana) * sim.MaterialPrice(Mat.Mana));
                    double totalEconCost = totalBuyCost + ownedMatCost;

                    // Estimate best achievable sale price across eligible factions
                    double expectedSale = EstimateExpectedSalePrice(sim, p, bp, fake, craftTime, probRed);
                    if (expectedSale <= 0.0)
                    {
                        continue;
                    }

                    double profit = expectedSale - totalEconCost;
                    double minProfit = endgameCashPriority ? 10.0 : 25.0;
                    if (profit < minProfit)
                    {
                        continue;
                    }

                    // Core metric: gold profit per slot-second
                    double score = profit / craftTime;

                    // Penalize over-concentrating the same blueprint in warehouse + active crafts
                    int existingCount = p.WarehouseCount(bp.Id) + CountCraftingBp(p, bp.Id);
                    if (existingCount >= 2)
                    {
                        score *= (existingCount == 2) ? 0.72 : 0.45;
                    }

                    // Sealed bid synergy: if we need 1 more item and can finish before sealed bid closes
                    if (!fake && sim.Bid != null && sim.Bid.Active && sim.Bid.BlueprintId == bp.Id)
                    {
                        if (sim.Bid.EndTime - sim.T > craftTime + 1.5 && p.WarehouseCount(bp.Id) == sim.Bid.Quantity - 1)
                        {
                            score *= 1.45;
                        }
                    }

                    // Fake bonus vs risk discount
                    if (fake)
                    {
                        // Strong bonus when sabotaging the enemy of our bond winner; conservative otherwise
                        if (_preferredWinner >= 0)
                        {
                            score *= 1.08;
                        }
                        else
                        {
                            score *= 0.80;
                        }
                    }

                    if (!best.Valid || score > best.Score || (Math.Abs(score - best.Score) < 1e-6 && bp.Id < best.BlueprintId))
                    {
                        best.Valid = true;
                        best.BlueprintId = bp.Id;
                        best.Fake = fake;
                        best.Score = score;
                        best.NeedIron = needIron;
                        best.NeedPowder = needPowder;
                        best.NeedMana = needMana;
                        best.MissingIron = missIron;
                        best.MissingPowder = missPowder;
                        best.MissingMana = missMana;
                        best.BuyCost = totalBuyCost;
                    }
                }
            }

            return best;
        }

        private double EstimateExpectedSalePrice(MatchSim sim, PlayerState p, Blueprint bp, bool fake, double craftTime, double probRed)
        {
            double bestVal = 0.0;

            for (int f = 0; f < 2; f++)
            {
                Faction fac = (Faction)f;
                if (!IsFactionEligibleForOrder(sim, p, fac))
                {
                    continue;
                }
                if (fake)
                {
                    if (_preferredWinner == f)
                    {
                        continue;
                    }
                    if (!CanSafelySellFakeTo(sim, p, f))
                    {
                        continue;
                    }
                }

                double distress = sim.Distress(fac);
                bool willStillBeUrgent = IsUrgent(sim, bp.Id, fac)
                                      && (sim.UrgentTimer != null && sim.UrgentTimer.Length > f && sim.UrgentTimer[f] >= craftTime + 5.0);

                int ceiling = willStillBeUrgent
                    ? (int)Math.Floor((double)Balance.UrgentCeilingPrice(bp, distress))
                    : (int)Math.Floor((double)Balance.CeilingPrice(bp, distress));

                // Discount slightly for expected market competition
                double val = ceiling * 0.93;

                // Prefer crafting weapons our winning horse wants (builds BondCap & combat strength)
                if (!fake && _preferredWinner == f)
                {
                    val *= 1.08;
                }

                if (val > bestVal)
                {
                    bestVal = val;
                }
            }

            return bestVal;
        }

        private bool HasSafeFakeTarget(MatchSim sim, PlayerState p)
        {
            if (_preferredWinner >= 0)
            {
                int loser = 1 - _preferredWinner;
                return CanSafelySellFakeTo(sim, p, loser);
            }
            return CanSafelySellFakeTo(sim, p, 0) || CanSafelySellFakeTo(sim, p, 1);
        }

        private bool CanSafelySellFakeTo(MatchSim sim, PlayerState p, int targetFaction)
        {
            Faction fac = (Faction)targetFaction;
            if (!IsFactionEligibleForOrder(sim, p, fac))
            {
                return false;
            }
            int other = 1 - targetFaction;

            // Strict suspicion control to avoid 45s blacklist (especially on preferred winner)
            double maxTargetSusp = (_preferredWinner >= 0 && targetFaction == 1 - _preferredWinner) ? 2.1 : 1.0;
            double maxOtherSusp = (_preferredWinner == other) ? 1.15 : 1.3;

            return (_estSuspicion[targetFaction] < maxTargetSusp) && (_estSuspicion[other] < maxOtherSusp);
        }

        private int CountFakesInFlight(PlayerState p, int me)
        {
            int count = 0;
            if (p.Crafts != null)
            {
                for (int i = 0; i < p.Crafts.Count; i++)
                {
                    if (p.Crafts[i] != null && p.Crafts[i].Fake)
                    {
                        count++;
                    }
                }
            }
            if (p.Items != null)
            {
                for (int i = 0; i < p.Items.Count; i++)
                {
                    Item it = p.Items[i];
                    if (it != null && it.Fake && it.Owner == me && !it.InArsenal)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private int CountCraftingBp(PlayerState p, int bpId)
        {
            int count = 0;
            if (p.Crafts != null)
            {
                for (int i = 0; i < p.Crafts.Count; i++)
                {
                    if (p.Crafts[i] != null && p.Crafts[i].BlueprintId == bpId)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        // =========================================================================
        // Decision Point 1: Opportunistic Material Buying & Phase Pre-Buying
        // =========================================================================

        private void BuyOpportunisticMaterials(MatchSim sim, PlayerState p, int me, double remTime, bool endgameCashPriority)
        {
            if (endgameCashPriority || remTime < 65.0)
            {
                return;
            }
            if (sim.MatStock == null || sim.MatMax == null || sim.MatStock.Length < 3 || sim.MatMax.Length < 3)
            {
                return;
            }

            // Include materials needed by currently unlocked OR about-to-unlock blueprints (+18s lookahead)
            int upcomingPhaseIdx = Balance.PhaseIndex(Balance.PhaseAt(sim.T + 18.0));
            int[] maxRecipeNeed = new int[3];
            foreach (Blueprint bp in Blueprints.All)
            {
                if (bp == null || !Blueprints.Unlocked(bp.Id, upcomingPhaseIdx))
                {
                    continue;
                }
                if (bp.Iron > maxRecipeNeed[0]) maxRecipeNeed[0] = bp.Iron;
                if (bp.Powder > maxRecipeNeed[1]) maxRecipeNeed[1] = bp.Powder;
                if (bp.Mana > maxRecipeNeed[2]) maxRecipeNeed[2] = bp.Mana;
            }

            // Cash reserve: protect liquidity for bonds / emergencies
            double cashReserve = (_preferredWinner >= 0 && sim.T >= 220.0)
                ? (350.0 + p.CraftSlots * 90.0)
                : (220.0 + p.CraftSlots * 70.0);

            for (int m = 0; m < 3; m++)
            {
                if (maxRecipeNeed[m] <= 0 || sim.MatMax[m] <= 0)
                {
                    continue;
                }

                // Target buffer: ~1.8x max recipe need (capped cleanly so we never hoard too much)
                int targetHold = Math.Max(maxRecipeNeed[m] + 2, (int)Math.Ceiling(maxRecipeNeed[m] * 1.7));
                if (targetHold > 16)
                {
                    targetHold = 16;
                }

                int currentHold = p.Materials[m];
                if (currentHold >= targetHold)
                {
                    continue;
                }

                // Only buy opportunistically when market stock is abundant (price near 1.0x floor)
                double stockRatio = (double)sim.MatStock[m] / sim.MatMax[m];
                if (stockRatio < 0.72)
                {
                    continue;
                }

                int maxToBuy = Math.Min(targetHold - currentHold, 4);
                Mat matEnum = (Mat)m;

                for (int k = 0; k < maxToBuy; k++)
                {
                    if (!sim.Running || sim.MatStock[m] < 1)
                    {
                        break;
                    }
                    double curRatio = (double)sim.MatStock[m] / sim.MatMax[m];
                    if (curRatio < 0.65)
                    {
                        break;
                    }
                    int unitPrice = sim.MaterialPrice(matEnum);
                    if (unitPrice <= 0 || (double)p.Cash - unitPrice < cashReserve)
                    {
                        break;
                    }
                    string err = sim.DoBuyMaterial(me, matEnum, 1, false);
                    if (err != null)
                    {
                        break;
                    }
                }
            }
        }

        private int CalcSafeBatchMatCost(MatchSim sim, Mat m, int amount)
        {
            if (amount <= 0)
            {
                return 0;
            }
            int idx = (int)m;
            if (sim.MatStock == null || sim.MatStock.Length <= idx)
            {
                return int.MaxValue;
            }
            int stock = sim.MatStock[idx];
            if (stock < amount)
            {
                return int.MaxValue;
            }

            long total = 0;
            for (int i = 0; i < amount; i++)
            {
                int s1 = stock - i;
                int s2 = (s1 > 0) ? (s1 - 1) : 0;
                int p1 = sim.MaterialPrice(m, s1);
                int p2 = sim.MaterialPrice(m, s2);
                int unitPrice = (p1 > p2) ? p1 : p2;
                if (unitPrice < 0)
                {
                    return int.MaxValue;
                }
                total += unitPrice;
                if (total > int.MaxValue)
                {
                    return int.MaxValue;
                }
            }
            return (int)total;
        }

        private bool BuyMaterialSafe(MatchSim sim, PlayerState p, int me, Mat m, int amount)
        {
            int idx = (int)m;
            for (int i = 0; i < amount; i++)
            {
                if (!sim.Running || sim.MatStock[idx] < 1)
                {
                    return false;
                }
                int unitPrice = sim.MaterialPrice(m);
                if (unitPrice <= 0 || (double)p.Cash < unitPrice)
                {
                    return false;
                }
                string err = sim.DoBuyMaterial(me, m, 1, false);
                if (err != null)
                {
                    return false;
                }
            }
            return true;
        }

        private int EstimateCurrentBlueprintMatCost(MatchSim sim, Blueprint bp, bool fake)
        {
            int iron = fake ? ((bp.Iron + 1) / 2) : bp.Iron;
            int powder = fake ? ((bp.Powder + 1) / 2) : bp.Powder;
            int mana = fake ? ((bp.Mana + 1) / 2) : bp.Mana;
            return iron * sim.MaterialPrice(Mat.Iron)
                 + powder * sim.MaterialPrice(Mat.Gunpowder)
                 + mana * sim.MaterialPrice(Mat.Mana);
        }

        // =========================================================================
        // Decision Point 7: Bonds & War Market (Fund / WarSabotage / Exclusive)
        // =========================================================================

        private void ManageBondsAndWarMarket(MatchSim sim, PlayerState p, int me, double probRed, double remTime)
        {
            double probBlue = 1.0 - probRed;

            // --- A. Cut-loss bond selling only on severe war reversal ---
            for (int f = 0; f < 2; f++)
            {
                int held = (p.Bonds != null && p.Bonds.Length > f) ? p.Bonds[f] : 0;
                if (held <= 0)
                {
                    continue;
                }
                double probF = (f == 0) ? probRed : probBlue;
                if (sim.T >= 200.0 && probF < 0.28)
                {
                    int sellPrice = sim.BondSellPrice((Faction)f);
                    double holdEv = probF * 1000.0;
                    if (sellPrice > holdEv + 85.0)
                    {
                        sim.DoSellBond(me, (Faction)f, held);
                    }
                }
            }

            // --- B. Buying positive-EV bonds on the winning faction ---
            int buyTarget = _preferredWinner;
            if (buyTarget < 0)
            {
                buyTarget = (probRed >= 0.5) ? 0 : 1;
            }

            Faction buyFac = (Faction)buyTarget;
            double winProb = (buyTarget == 0) ? probRed : probBlue;

            double minProb;
            double minEdge;
            double workingReserve;

            if (remTime <= 40.0 || IsKnockoutImminent(sim))
            {
                minProb = 0.65;
                minEdge = 25.0;
                workingReserve = 0.0;
            }
            else if (sim.T >= 420.0)
            {
                minProb = 0.62;
                minEdge = 55.0;
                workingReserve = 160.0 + p.CraftSlots * 55.0;
            }
            else if (sim.T >= 180.0)
            {
                minProb = 0.60;
                minEdge = (winProb >= 0.72) ? 65.0 : 95.0;
                workingReserve = 240.0 + p.CraftSlots * 105.0;
            }
            else
            {
                minProb = 0.68;
                minEdge = 150.0;
                workingReserve = 320.0 + p.CraftSlots * 140.0;
            }

            if (winProb >= minProb)
            {
                for (int guard = 0; guard < 25; guard++)
                {
                    if (!sim.Running)
                    {
                        break;
                    }
                    int cap = p.BondCap(buyTarget);
                    int held = (p.Bonds != null && p.Bonds.Length > buyTarget) ? p.Bonds[buyTarget] : 0;
                    if (held >= cap)
                    {
                        break;
                    }

                    int bondPrice = sim.BondPrice(buyFac);
                    if (bondPrice <= 0)
                    {
                        break;
                    }

                    double ev = winProb * 1000.0 - bondPrice;
                    if (ev < minEdge)
                    {
                        break;
                    }
                    if ((double)p.Cash - bondPrice < workingReserve)
                    {
                        break;
                    }

                    string err = sim.DoBuyBond(me, buyFac, 1);
                    if (err != null)
                    {
                        break;
                    }
                }
            }

            // --- C. War Market Interventions (locked in last 30s) ---
            if (sim.WarMarketLocked || sim.T >= WarLockSafeTime)
            {
                return;
            }

            if (_preferredWinner < 0)
            {
                return;
            }

            int winner = _preferredWinner;
            int loser = 1 - winner;
            Faction winnerFac = (Faction)winner;
            Faction loserFac = (Faction)loser;
            int winnerBonds = (p.Bonds != null && p.Bonds.Length > winner) ? p.Bonds[winner] : 0;
            double winnerProb = (winner == 0) ? probRed : probBlue;

            // Exclusive auction check: because ExclAuction's minimum/highest bid and post-win holder
            // are not exposed in the read-only API, we intentionally skip blind bidding here to avoid
            // failed bids or self-lockout, while strictly respecting sim.ExclActive in order routing.
            bool auctionOpen = (sim.AuctionOf(winnerFac) != null) || (sim.AuctionOf(loserFac) != null);
            if (auctionOpen && sim.MyExclBid(me, winnerFac) > 0)
            {
                // Keep reference clean; no blind re-bids
            }

            // Only spend on Fund / WarSabotage when we hold real bond exposure and war is contested
            if (winnerBonds < 2)
            {
                return;
            }
            if (winnerProb > 0.87 || winnerProb < 0.36)
            {
                return;
            }

            double stake = winnerBonds * 1000.0;
            double warCashFloor = (remTime <= 75.0) ? 120.0 : (260.0 + p.CraftSlots * 70.0);

            // C1. Fund our winning faction (20s cooldown)
            if (sim.T - _lastFundTime >= FundCooldown)
            {
                double winnerHp = GetHpRatio(sim, winner);
                bool underPressure = (winnerHp < 0.62)
                                  || (winner == 0 && sim.Z > 56.0)
                                  || (winner == 1 && sim.Z < 44.0);

                // Item 0 = Army Pay, 1 = Castle Defense, 2 = Conscription
                int[] priorityOrder = underPressure ? new int[] { 1, 2, 0 } : new int[] { 0, 2, 1 };

                int chosenItem = -1;
                int chosenCost = int.MaxValue;
                for (int i = 0; i < priorityOrder.Length; i++)
                {
                    int item = priorityOrder[i];
                    if (sim.FundActive(winnerFac, item))
                    {
                        continue;
                    }
                    int cost = sim.FundCostFor(winnerFac, item);
                    if (cost <= 0)
                    {
                        continue;
                    }
                    // ROI cap: do not overpay after heavy escalation
                    if (cost <= (int)(stake * 0.16) && (double)p.Cash - cost >= warCashFloor)
                    {
                        chosenItem = item;
                        chosenCost = cost;
                        break;
                    }
                }

                if (chosenItem >= 0 && chosenCost > 0 && (double)p.Cash >= chosenCost)
                {
                    string err = sim.DoFundWar(me, winnerFac, chosenItem);
                    if (err == null)
                    {
                        _lastFundTime = sim.T;
                    }
                }
            }

            // C2. Sabotage opposing faction (35s cooldown, requires big bond stake & high cash buffer)
            if (sim.T - _lastWSabTime >= WSabCooldown && winnerBonds >= 3 && (double)p.Cash >= _minWSabCash)
            {
                // Prefer timed debuffs: item 0 (Cut Supply) or item 2 (Bribe Commander)
                int sabItem = -1;
                if (!sim.WSabActive(loserFac, 0))
                {
                    sabItem = 0;
                }
                else if (!sim.WSabActive(loserFac, 2))
                {
                    sabItem = 2;
                }

                if (sabItem >= 0)
                {
                    string err = sim.DoWarSabotage(me, sabItem, loserFac);
                    if (err == null)
                    {
                        _lastWSabTime = sim.T;
                    }
                    else
                    {
                        // Back off cleanly if cost exceeded our conservative estimate
                        _minWSabCash += 350;
                        _lastWSabTime = sim.T;
                    }
                }
            }
        }

        // =========================================================================
        // Helper Utilities
        // =========================================================================

        private bool IsFactionEligibleForOrder(MatchSim sim, PlayerState p, Faction f)
        {
            return !p.IsBlacklisted(f, sim.T) && !sim.ExclActive(f);
        }

        private bool IsUrgent(MatchSim sim, int bpId, Faction f)
        {
            int idx = (int)f;
            return sim.UrgentBp != null && sim.UrgentBp.Length > idx && sim.UrgentBp[idx] == bpId;
        }

        private int GetCeilingPrice(MatchSim sim, Blueprint bp, Faction f)
        {
            double distress = sim.Distress(f);
            double raw = IsUrgent(sim, bp.Id, f)
                ? (double)Balance.UrgentCeilingPrice(bp, distress)
                : (double)Balance.CeilingPrice(bp, distress);
            int val = (int)Math.Floor(raw);
            return (val > 0) ? val : 0;
        }

        private int CountMyActiveOrders(MatchSim sim, int me)
        {
            if (sim.Orders == null)
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o != null && o.Seller == me)
                {
                    count++;
                }
            }
            return count;
        }

        private int CompareFreeItems(FreeItemEntry a, FreeItemEntry b)
        {
            if (a.Priority > b.Priority) return -1;
            if (a.Priority < b.Priority) return 1;
            if (a.Item.Id < b.Item.Id) return -1;
            if (a.Item.Id > b.Item.Id) return 1;
            return 0;
        }

        private double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}