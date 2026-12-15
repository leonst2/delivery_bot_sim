using System;
using System.Collections.Generic;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// The zone code table: the single definition of the byte values in the zone layer (PGM cell values). The core's
    /// allowed-codes parameter and the README refer to the same numbers, so change them together. The values are stable,
    /// so only append.
    /// </summary>
    public static class ZoneCode
    {
        /// <summary>No data: outside the city, or no surface covers the cell.</summary>
        public const byte NoData = 0;

        /// <summary>Background ground (chunk ground): everything OSM does not describe, including unmapped grass.</summary>
        public const byte Ground = 1;

        public const byte Street = 2;
        public const byte Sidewalk = 3;
        public const byte CrosswalkMarked = 4;
        public const byte CrosswalkUnmarked = 5;
        public const byte TrafficIsland = 6;
        public const byte Tram = 7;
        public const byte Meadow = 8;
        public const byte Water = 9;

        /// <summary>A bridge deck that carries a sidewalk.</summary>
        public const byte BridgeSidewalk = 10;

        /// <summary>Solid building footprint (set by the rasterizer, not by a surface piece).</summary>
        public const byte Building = 11;

        /// <summary>All codes except <see cref="NoData"/>, ascending.</summary>
        public static readonly byte[] All =
        {
            Ground, Street, Sidewalk, CrosswalkMarked, CrosswalkUnmarked, TrafficIsland, Tram, Meadow, Water, BridgeSidewalk, Building
        };

        /// <summary>The default allowed set: sidewalk, marked crosswalk, traffic island and the sidewalk bridge deck.</summary>
        public static readonly byte[] DefaultAllowed = { Sidewalk, CrosswalkMarked, TrafficIsland, BridgeSidewalk };

        public static bool IsAllowed(byte code)
        {
            return Array.IndexOf(DefaultAllowed, code) >= 0;
        }

        /// <summary>The zone code of a surface piece: class, marked flag and bridge flag. Classes that make no surface map to Ground.</summary>
        public static byte FromPiece(SurfacePiece piece)
        {
            return FromClass(piece.Class, piece.Marked, piece.IsBridge);
        }

        public static byte FromClass(CityClass cityClass, bool marked, bool isBridge)
        {
            switch (cityClass)
            {
                case CityClass.Street: return Street;
                case CityClass.Sidewalk: return isBridge ? BridgeSidewalk : Sidewalk;
                case CityClass.Crosswalk: return marked ? CrosswalkMarked : CrosswalkUnmarked;
                case CityClass.TrafficIsland: return TrafficIsland;
                case CityClass.Tram: return Tram;
                case CityClass.Meadow: return Meadow;
                case CityClass.Water: return Water;
                case CityClass.Building: return Building;
                default: return Ground;
            }
        }

        /// <summary>
        /// Tie-break between overlapping pieces of equal height: the higher priority wins. Distinct for every code (a total order);
        /// the marked crosswalk beats the street it crosses, the building beats everything.
        /// </summary>
        public static int ClassPriority(byte code)
        {
            switch (code)
            {
                case NoData: return 0;
                case Ground: return 1;
                case Meadow: return 2;
                case Water: return 3;
                case Street: return 4;
                case Tram: return 5;
                case Sidewalk: return 6;
                case BridgeSidewalk: return 7;
                case TrafficIsland: return 8;
                case CrosswalkUnmarked: return 9;
                case CrosswalkMarked: return 10;
                case Building: return 11;
                default: return -1;
            }
        }

        /// <summary>
        /// Which allowed code a coarse cell takes when several allowed codes meet in one block: the higher value wins. Only the
        /// allowed codes are ranked (the marked crosswalk first, so a narrow crossing keeps its identity), the rest return 0.
        /// </summary>
        public static int DownsamplePriority(byte code)
        {
            switch (code)
            {
                case CrosswalkMarked: return 4;
                case TrafficIsland: return 3;
                case BridgeSidewalk: return 2;
                case Sidewalk: return 1;
                default: return 0;
            }
        }
    }
}
