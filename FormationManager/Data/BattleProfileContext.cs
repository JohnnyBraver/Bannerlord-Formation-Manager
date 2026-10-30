using System;
using System.Collections.Generic;
using System.Linq;

namespace FormationManager.Data
{
    /// <summary>Detached from the library and campaign; shared-profile updates cannot mutate a battle.</summary>
    public sealed class BattleProfileContext
    {
        public ProfileConfiguration Configuration { get; }
        public string Name { get; }
        public Dictionary<string, Dictionary<int, int>> InitialDistribution { get; private set; } = new();
        public Dictionary<string, Dictionary<int, int>> ReinforcementProportions { get; private set; } = new();

        public BattleProfileContext(ProfileConfiguration configuration, string name)
        {
            Configuration = configuration.Clone();
            Name = name;
        }

        public void SetBaseline(Dictionary<string, Dictionary<int, int>> distribution)
        {
            InitialDistribution = Copy(distribution);
            ReinforcementProportions.Clear();
        }

        public bool HasDistributionChanges(Dictionary<string, Dictionary<int, int>> current)
            => InitialDistribution.Keys.Concat(current.Keys).Distinct().Any(key => !Same(Get(InitialDistribution, key), Get(current, key)));

        public void CaptureManualChanges(Dictionary<string, Dictionary<int, int>> current)
        {
            ReinforcementProportions = current.Where(pair => !Same(Get(InitialDistribution, pair.Key), pair.Value))
                .ToDictionary(pair => pair.Key, pair => pair.Value.Where(p => p.Value > 0).ToDictionary(p => p.Key, p => p.Value));
        }

        public int? ResolveOverride(string group, IReadOnlyDictionary<int, int> liveCounts)
        {
            if (!ReinforcementProportions.TryGetValue(group, out var weights) || weights.Count == 0) return null;
            return FormationPlanAllocator.SelectReinforcementFormationIndex(new Dictionary<int, int>(), weights, liveCounts, weights.Keys.Min());
        }

        public BattleProfileContext Clone()
        {
            var clone = new BattleProfileContext(Configuration, Name);
            clone.InitialDistribution = Copy(InitialDistribution);
            clone.ReinforcementProportions = Copy(ReinforcementProportions);
            return clone;
        }

        private static Dictionary<int, int> Get(Dictionary<string, Dictionary<int, int>> data, string key)
            => data.TryGetValue(key, out var counts) ? counts : new Dictionary<int, int>();
        private static bool Same(Dictionary<int, int> left, Dictionary<int, int> right)
            => left.Where(p => p.Value > 0).OrderBy(p => p.Key).SequenceEqual(right.Where(p => p.Value > 0).OrderBy(p => p.Key));
        private static Dictionary<string, Dictionary<int, int>> Copy(Dictionary<string, Dictionary<int, int>> data)
            => data.ToDictionary(pair => pair.Key, pair => pair.Value.ToDictionary(p => p.Key, p => p.Value));
    }
}
