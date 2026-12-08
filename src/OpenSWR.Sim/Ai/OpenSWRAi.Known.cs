namespace OpenSWR.Sim.Ai;

/// <summary>The computer opponent controller, the side's knowledge of contents and strength for one decision.</summary>
public sealed partial class OpenSWRController
{
    /// <summary>
    /// What the side knows of contents and strength, for one decision: the side's view contents of a container (real
    /// contents it
    /// sees plus frozen views parented to it, Existing and not Destroyed: <see cref="ScreenViews.Existing"/>'s reading,
    /// indexed once).
    /// </summary>
    internal sealed class Known
    {
        readonly GameState _game;
        readonly Owner _side;
        readonly Dictionary<uint, int> _values = [];
        // Per container, read once (the views do not change while a Known is in use).
        readonly Dictionary<GameObject, List<ViewObject>> _contents = [];
        // Per owner, counted once from the contents above.
        readonly Dictionary<Owner, (int Ships, int Fighters)> _fleetUnits = [];

        /// <summary>The knowledge of <paramref name="side"/> in <paramref name="game"/>, read lazily.</summary>
        public Known(GameState game, Owner side)
        {
            (_game, _side) = (game, side);
        }

        /// <summary>The side's view contents of a container, by key.</summary>
        public IReadOnlyList<ViewObject> Contents(GameObject container)
        {
            if (!_contents.TryGetValue(container, out List<ViewObject>? seen))
            {
                _contents[container] = seen = Collect(container);
            }

            return seen;
        }

        List<ViewObject> Collect(GameObject container)
        {
            var objects = new List<GameObject>();
            var listed = new HashSet<GameObject>();
            foreach (GameObject content in container.Contents)
            {
                if (ScreenViews.Sees(content, _side))
                {
                    objects.Add(content);
                    listed.Add(content);
                }
            }

            foreach (GameObject frozen in _game.Views.ParentedTo(container, _side))
            {
                if (!ScreenViews.Sees(frozen, _side) && listed.Add(frozen))
                {
                    objects.Add(frozen);
                }
            }

            var seen = new List<ViewObject>(objects.Count);
            foreach (GameObject candidate in objects)
            {
                if (ScreenViews.View(_game, candidate, _side) is { Existing: true, Destroyed: false } view)
                {
                    seen.Add(view);
                }
            }

            return KeyOrder.Sorted(seen, v => v.Object.Key);
        }

        /// <summary>
        /// The capital ships and fighters known in <paramref name="owner"/>'s fleets over all systems: the fleets'
        /// direct contents, plus the fighters aboard those contents.
        /// </summary>
        public (int Ships, int Fighters) FleetUnits(Owner owner)
        {
            if (_fleetUnits.TryGetValue(owner, out (int Ships, int Fighters) counts))
            {
                return counts;
            }

            var units = _game.Systems.SelectMany(s => Fleets(s, owner)).SelectMany(Contents).ToList();
            int ships = units.Count(v => Family.IsCapitalShip(v.Object.Type));
            int fighters = units.Count(v => Family.IsFighter(v.Object.Type))
                + units.Sum(v => Contents(v.Object).Count(c => Family.IsFighter(c.Object.Type)));
            return _fleetUnits[owner] = (ships, fighters);
        }

        /// <summary>
        /// Fleets of <paramref name="owner"/> in the side's view of a system (Enroute ones included).
        /// </summary>
        public List<GameObject> Fleets(StarSystem system, Owner owner) =>
            [.. Contents(system).Where(v => v.Object is Fleet && v.Owner == owner).Select(v => v.Object)];

        /// <summary>Whether the side's view of a system holds any fleet of <paramref name="owner"/>.</summary>
        public bool HasFleets(StarSystem system, Owner owner) =>
            Contents(system).Any(v => v.Object is Fleet && v.Owner == owner);

        /// <summary>
        /// Known combat value of <paramref name="owner"/>'s units in a container and in its fleets and ships, from the
        /// definitions.
        /// </summary>
        public int Strength(GameObject container, Owner owner)
        {
            int sum = 0;
            foreach (ViewObject view in Contents(container).Where(v => v.Owner == owner))
            {
                sum += Value(view.Object.Type);
                if (view.Object is Fleet || Family.IsCapitalShip(view.Object.Type))
                {
                    sum += Strength(view.Object, owner);
                }
            }
            return sum;
        }

        /// <summary>
        /// Unit value: capital ships total attack + shield + hull, fighters total
        /// attack + shield, troops attack + defence, defence facilities attack + shield; others 0.
        /// </summary>
        public int Value(uint type)
        {
            if (_values.TryGetValue(type, out int value))
            {
                return value;
            }

            GameDefinitions definitions = _game.Definitions;
            value = Family.Of(type) switch
            {
                >= Families.CapitalShip and < Families.Fighter =>
                    definitions.CapitalShip(type) is { } ship
                        ? (int)(ship.TotalAttackStrength + ship.ShieldStrength + ship.Hull)
                        : 0,
                >= Families.Fighter and < Families.Headquarters =>
                    definitions.Fighter(type) is { } fighter
                        ? (int)(fighter.TotalAttackStrength + fighter.ShieldStrength)
                        : 0,
                >= Families.Troop and < Families.CapitalShip =>
                    definitions.Troop(type) is { } troop
                        ? (int)(troop.AttackStrength + troop.DefenseStrength)
                        : 0,
                >= Families.IonCannon and < Families.Shipyard =>
                    definitions.DefenseFacility(type) is { } facility
                        ? (int)(facility.AttackStrength + facility.ShieldStrength)
                        : 0,
                _ => 0,
            };
            return _values[type] = value;
        }
    }
}
