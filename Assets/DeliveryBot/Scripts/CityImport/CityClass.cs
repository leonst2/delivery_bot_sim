namespace DeliveryBot.CityImport
{
    /// <summary>
    /// What an OSM element becomes in the generated city. Marked vs unmarked crosswalks are not two classes:
    /// <see cref="Crosswalk"/> carries <see cref="Classification.Marked"/> (only the marked ones count as a legal
    /// crossing for the robot). The numeric values are stable (they may end up in a zone raster), so only append.
    /// </summary>
    public enum CityClass
    {
        /// <summary>Has semantic tags but no rule matched; listed in the import summary for review.</summary>
        Unclassified = 0,

        /// <summary>Known and deliberately not modelled (metadata nodes, underground, zoning backdrops).</summary>
        Ignored = 1,

        /// <summary>Walkable or drivable background surface that is not otherwise classified (pitch, rail bed).</summary>
        Ground = 2,

        /// <summary>Carriageway for vehicles and bicycles. The robot must not drive here, except to cross.</summary>
        Street = 3,

        /// <summary>Walkways the robot may use: sidewalks, footways, paths, pedestrian zones, platforms.</summary>
        Sidewalk = 4,

        /// <summary>Pedestrian crossing; see <see cref="Classification.Marked"/>.</summary>
        Crosswalk = 5,

        /// <summary>Raised refuge between carriageways (area:highway=traffic_island).</summary>
        TrafficIsland = 6,

        /// <summary>Tram tracks and tram crossings, laid in the street.</summary>
        Tram = 7,

        /// <summary>Grass, flower beds, parks and gardens.</summary>
        Meadow = 8,

        /// <summary>Open water and waterways on the surface.</summary>
        Water = 9,

        /// <summary>Bridge outlines (man_made=bridge, building=bridge). Highway ways on a bridge keep their own class.</summary>
        Bridge = 10,

        Building = 11,

        /// <summary>Trees, tree rows and woods.</summary>
        Vegetation = 12,

        /// <summary>Fences, hedges, walls, kerbs, bollards and gates.</summary>
        Barrier = 13,

        /// <summary>Benches, lamps, bins, vending machines and other street furniture.</summary>
        Furniture = 14,

        Steps = 15
    }

    /// <summary>The classifier's verdict for one element.</summary>
    public readonly struct Classification
    {
        public CityClass Class { get; }

        /// <summary>Only meaningful for <see cref="CityClass.Crosswalk"/>.</summary>
        public bool Marked { get; }

        /// <summary>Name of the rule that matched ("override" for overrides.json).</summary>
        public string Rule { get; }

        public Classification(CityClass cityClass, bool marked, string rule)
        {
            Class = cityClass;
            Marked = marked;
            Rule = rule;
        }
    }
}
