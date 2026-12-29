using System;
using UnityEngine;

[Serializable]
internal sealed class CLeaderStudy
{
    public string id, title, fx, detail, icon, extension;
    public int[] cost, need;
    public bool any, infinite, temp;

    [Serializable]
    private sealed class CTable
    {
        public CLeaderStudy[] list = null;
    }

    private static CLeaderStudy[] _rows;
    private static readonly int[] Groups = { 4, 5, 1, 2, 7, 3, 6, 8, 9 };

    internal static CLeaderStudy Get(EBossSkill kind, int index)
    {
        _rows ??= JsonUtility.FromJson<CTable>(Resources.Load<TextAsset>("LeaderStudies").text).list;
        return _rows[index < 18 ? index : (Groups[(int)kind] - 1) * 36 + index];
    }
}

public sealed partial class CRecruitmentBuilding
{
    internal CBossHallOption HallSettings;
    private int[] _ranks = new int[54], _credits = new int[54];
    internal int Goal { get; private set; } = -1;
    internal long Order { get; private set; }
    private static long _sequence;
    internal EBossSkill Kind => BossDefinition.BossSkill.Kind;
    internal int Completed { get; private set; }
    internal float PassivePower => 1;
    internal float SkillPower => 1;
    internal int BranchCount(int index)
    {
        int count = 0;
        for (int i = index * 18; i < index * 18 + 18; i++)
        {
            count += Rank(i);
        }
        return count;
    }
    internal CLeaderStudy Node(int i) => CLeaderStudy.Get(Kind, i);
    internal int Rank(int i) => _ranks[i];
    internal int Credit(int i) => _credits[i];
    internal bool Graduate { get; private set; }
    internal bool FieldStudy => Kind == EBossSkill.Adaptation && Rank(25) > 0;
    internal bool Infinite(int i) => Node(i).infinite || Kind == EBossSkill.Adaptation && Node(i).cost.Length == 3;
    internal bool Done(int i) => !Infinite(i) && Rank(i) >= Node(i).cost.Length;
    internal float Value(int i, float first, float second = 0, float third = 0, float more = 0) =>
        Rank(i) switch { 0 => 0, 1 => first, 2 => second, _ => third + (Rank(i) - 3) * more };

    internal int Price(int i)
    {
        int rank = Rank(i);
        int[] prices = Node(i).cost;

        if (rank < prices.Length)
        {
            return prices[rank];
        }

        double cost = prices.Length == 3 ? prices[2] * 1.3 * Math.Pow(1.2, rank - 3) : 1000 * Math.Pow(1.32, rank);
        return (int)Math.Min(1000000000, Math.Round(cost / 10, MidpointRounding.AwayFromZero) * 10);
    }

    private int _paidStudies;
    internal bool ExchangeDue => Granted(EFacilityReward.Exchange) && _paidStudies + 1 >= Rules.ExchangeEvery;

    internal int StudyCost(int i)
    {
        int price = BeforeExchange(i);

        if (price <= 0 || !ExchangeDue)
        {
            return price;
        }

        return (int)Math.Ceiling(price * (100m - (decimal)Rules.ExchangeDiscount) / 100m);
    }

    private int BeforeExchange(int i)
    {
        int discount = i % 18 is 15 or 16 || Rank(i) >= 3 ? 0 : Discount;
        return (int)(((long)(Price(i) - Credit(i)) * (100 - discount) + 99) / 100);
    }

    internal bool Ready(int i)
    {
        CLeaderStudy node = Node(i);

        foreach (int j in node.need)
        {
            if ((Rank(j) > 0) == node.any)
            {
                return node.any;
            }
        }

        return !node.any;
    }

    internal void ReserveStudy(int i)
    {
        Goal = i == Goal || Done(i) ? -1 : i;
        Order = ++_sequence;
    }

    // Only 05 has an alternative prerequisite. Compare both complete paths to share 03 with 06.
    private ulong Path(int i, bool right)
    {
        ulong bits = 1UL << i;

        if (!Ready(i))
        {
            CLeaderStudy node = Node(i);

            if (node.any)
            {
                return bits | Path(node.need[right ? 1 : 0], right);
            }

            foreach (int j in node.need)
            {
                if (Rank(j) == 0)
                {
                    bits |= Path(j, right);
                }
            }
        }

        return bits;
    }

    internal int NextStudy()
    {
        ulong path = ulong.MaxValue;

        if (Goal >= 0)
        {
            path = Path(Goal, false);
            ulong other = Path(Goal, true);
            long delta = 0;

            for (int i = 0; i < 54; i++)
            {
                ulong bit = 1UL << i;

                if (((path ^ other) & bit) != 0)
                {
                    delta += ((path & bit) != 0 ? 1 : -1) * (Price(i) - Credit(i));
                }
            }

            if (delta > 0)
            {
                path = other;
            }
        }

        int best = -1, min = int.MaxValue;

        for (int i = 0; i < 54; i++)
        {
            if ((path & (1UL << i)) == 0 || Goal < 0 && i % 18 == 17 || Done(i) || !Ready(i))
            {
                continue;
            }

            int cost = Price(i) - Credit(i);

            if (cost < min)
            {
                best = i;
                min = cost;
            }
        }

        return best;
    }

    internal void Study(int points)
    {
        if (!FieldStudy || LiveBoss == null || !LiveBoss.IsAlive)
        {
            return;
        }

        int i = NextStudy();

        if (i >= 0)
        {
            _credits[i] = Math.Min(Price(i), Credit(i) + points);

            if (Credit(i) == Price(i))
            {
                BuyStudy(i, "현장 학습");
            }
        }
    }

    internal bool BuyStudy(int i, string mode = "수동")
    {
        if (i < 0 || i >= 54 || !isActiveAndEnabled || BossDefinition == null || Done(i) || !Ready(i))
        {
            return false;
        }

        int cost = StudyCost(i);
        bool countsForExchange = Granted(EFacilityReward.Exchange) && (cost > 0 || BeforeExchange(i) > 0);
        bool grant = cost>0 && !Infinite(i) && _sponsored;
        if (!_wallet.TrySpend(cost, "대장 연구"))
        {
            return false;
        }

        if (countsForExchange)
        {
            _paidStudies = _paidStudies + 1 >= Rules.ExchangeEvery ? 0 : _paidStudies + 1;
        }

        CSoundManager.Bank?.LeaderResearch.Play();
        CGameplayStats.Active?.Purchased(this, i, cost, mode);
        _credits[i] = 0;
        _ranks[i]++;
        Completed++;
        if (Kind == EBossSkill.Adaptation && Rank(35) > 0 && !Graduate)
        {
            Graduate = true;
            for (int j = 0; j < 54; j++)
            {
                if (j % 18 < 15 && Node(j).cost.Length == 3 && Rank(j) < 3)
                {
                    Graduate = false;
                    break;
                }
            }
        }

        if (Goal == i && Done(i))
        {
            Goal = -1;
        }

        if (LiveBoss != null && LiveBoss.IsAlive)
        {
            LiveBoss.Stats.RefreshStudies(true);
            if (grant)
            {
                LiveBoss.Stats.SponsorBarrier(_sponsorTag);
            }
        }

        return true;
    }
}

public sealed partial class CVillageConstruction
{
    internal bool StudiesOpen;
    private float _nextResearch;

    private void TickReservations()
    {
        if (Time.timeScale == 0 || Time.time < _nextResearch)
        {
            return;
        }

        _nextResearch = Time.time + .5f;
        long last = 0;

        while (true)
        {
            CRecruitmentBuilding next = null;

            foreach (CRecruitmentBuilding hall in _built)
            {
                if (hall != null && hall.Goal >= 0 && hall.Order > last && hall.isActiveAndEnabled &&
                    !hall.FieldStudy && (next == null || hall.Order < next.Order))
                {
                    next = hall;
                }
            }

            if (next == null)
            {
                break;
            }

            last = next.Order;
            next.BuyStudy(next.NextStudy(), "예약");
        }
    }
}
