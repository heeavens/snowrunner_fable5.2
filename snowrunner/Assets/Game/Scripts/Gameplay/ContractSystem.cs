using System;
using System.Collections.Generic;
using System.Linq;

namespace Offroad.Gameplay
{
    /// <summary>Contract / task progression: availability, acceptance, deliveries and rewards.</summary>
    public class ContractSystem
    {
        readonly Dictionary<string, ContractSave> states = new Dictionary<string, ContractSave>();
        GameManager gm;

        public event Action<ContractDef> Revealed, Accepted, Completed;
        public event Action<ContractDef, int> Progressed;

        public void Init(GameManager g, SaveData d)
        {
            gm = g;
            states.Clear();
            foreach (var c in ContractCatalog.All)
            {
                var s = d.contracts.Find(x => x.id == c.id);
                if (s == null || s.progress == null || s.progress.Length != c.objectives.Count)
                {
                    s = new ContractSave
                    {
                        id = c.id,
                        state = c.startAvailable ? ContractState.Available : ContractState.Hidden,
                        progress = new int[c.objectives.Count]
                    };
                    d.contracts.RemoveAll(x => x.id == c.id);
                    d.contracts.Add(s);
                }
                states[c.id] = s;
            }
        }

        public ContractState State(string id) => states.TryGetValue(id, out var s) ? s.state : ContractState.Hidden;
        public int Progress(string id, int i) => states.TryGetValue(id, out var s) && i < s.progress.Length ? s.progress[i] : 0;

        public IEnumerable<ContractDef> WithState(ContractState st) => ContractCatalog.All.Where(c => State(c.id) == st);

        public int CompletedCount => ContractCatalog.All.Count(c => State(c.id) == ContractState.Completed);
        public bool AllDone => CompletedCount == ContractCatalog.All.Count;

        public void RevealTower(string tower)
        {
            foreach (var c in ContractCatalog.All)
                if (c.revealTower == tower) Reveal(c.id);
        }

        public void Reveal(string id)
        {
            if (!states.TryGetValue(id, out var s) || s.state != ContractState.Hidden) return;
            s.state = ContractState.Available;
            Revealed?.Invoke(ContractCatalog.Get(id));
        }

        public bool Accept(string id)
        {
            if (!states.TryGetValue(id, out var s) || s.state != ContractState.Available) return false;
            s.state = ContractState.Active;
            var def = ContractCatalog.Get(id);
            Accepted?.Invoke(def);
            if (string.IsNullOrEmpty(gm.data.tracked)) gm.data.tracked = id;
            // objectives already satisfied before acceptance (truck found earlier)
            for (int i = 0; i < def.objectives.Count; i++)
                if (def.objectives[i].type == ObjectiveType.FindTruck && gm.data.discovered.Contains(def.objectives[i].zone))
                    s.progress[i] = 1;
            CheckComplete(def);
            return true;
        }

        /// <summary>Which active contracts need this cargo at this zone (remaining count).</summary>
        public int Needed(string zone, CargoType cargo)
        {
            int n = 0;
            foreach (var c in ContractCatalog.All)
            {
                if (State(c.id) != ContractState.Active) continue;
                for (int i = 0; i < c.objectives.Count; i++)
                {
                    var o = c.objectives[i];
                    if (o.type == ObjectiveType.Deliver && o.zone == zone && o.cargo == cargo)
                        n += Math.Max(0, o.count - states[c.id].progress[i]);
                }
            }
            return n;
        }

        /// <summary>Does any (even not yet accepted) contract want this cargo here?</summary>
        public ContractDef WantsButInactive(string zone, CargoType cargo)
        {
            foreach (var c in ContractCatalog.All)
            {
                if (State(c.id) != ContractState.Available) continue;
                foreach (var o in c.objectives)
                    if (o.type == ObjectiveType.Deliver && o.zone == zone && o.cargo == cargo) return c;
            }
            return null;
        }

        public bool TryDeliver(string zone, CargoType cargo)
        {
            foreach (var c in ContractCatalog.All)
            {
                if (State(c.id) != ContractState.Active) continue;
                var s = states[c.id];
                for (int i = 0; i < c.objectives.Count; i++)
                {
                    var o = c.objectives[i];
                    if (o.type != ObjectiveType.Deliver || o.zone != zone || o.cargo != cargo || s.progress[i] >= o.count) continue;
                    s.progress[i]++;
                    Progressed?.Invoke(c, i);
                    CheckComplete(c);
                    return true;
                }
            }
            return false;
        }

        public void Visit(string zone)
        {
            foreach (var c in ContractCatalog.All)
            {
                if (State(c.id) != ContractState.Active) continue;
                var s = states[c.id];
                for (int i = 0; i < c.objectives.Count; i++)
                {
                    var o = c.objectives[i];
                    if ((o.type == ObjectiveType.Visit || o.type == ObjectiveType.FindTruck) && o.zone == zone && s.progress[i] < 1)
                    {
                        s.progress[i] = 1;
                        Progressed?.Invoke(c, i);
                        CheckComplete(c);
                    }
                }
            }
        }

        public bool ObjectiveDone(ContractDef c, int i) => Progress(c.id, i) >= (c.objectives[i].type == ObjectiveType.Deliver ? c.objectives[i].count : 1);

        void CheckComplete(ContractDef c)
        {
            var s = states[c.id];
            if (s.state != ContractState.Active) return;
            for (int i = 0; i < c.objectives.Count; i++)
                if (!ObjectiveDone(c, i)) return;
            s.state = ContractState.Completed;
            if (gm.data.tracked == c.id) gm.data.tracked = WithState(ContractState.Active).FirstOrDefault()?.id;
            gm.AddMoney(c.money);
            gm.AddXp(c.xp);
            if (!string.IsNullOrEmpty(c.setsFlag)) gm.SetFlag(c.setsFlag);
            Completed?.Invoke(c);
        }

        /// <summary>Zones the tracked contract still needs (for waypoints).</summary>
        public string NextZone(string id)
        {
            var c = ContractCatalog.Get(id);
            if (c == null) return null;
            for (int i = 0; i < c.objectives.Count; i++)
                if (!ObjectiveDone(c, i)) return c.objectives[i].zone;
            return null;
        }
    }
}
