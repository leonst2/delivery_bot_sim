using System;
using DeliveryBot.CityImport;
using Unity.Collections;
using UnityEngine;

namespace DeliveryBot.Minimap
{
    /// <summary>
    /// Colours of a zone grid cell (nav_msgs/OccupancyGrid whose cell value is a <see cref="ZoneCode"/>).
    /// Allowed zones (street-side walkways and marked crossings) are bright; buildings, water and ground stay dark or muted.
    /// All colours are opaque, so the zone layer fully covers whatever lies below it. Negative and unknown codes
    /// (above the last defined code) use the no-data colour.
    /// </summary>
    public static class ZonePalette
    {
        public static readonly Color32 NoData = new Color32(24, 24, 28, 255);
        public static readonly Color32 Ground = new Color32(70, 72, 66, 255);
        public static readonly Color32 Street = new Color32(110, 114, 124, 255);
        public static readonly Color32 Sidewalk = new Color32(235, 215, 150, 255);
        public static readonly Color32 CrosswalkMarked = new Color32(255, 255, 255, 255);
        public static readonly Color32 CrosswalkUnmarked = new Color32(190, 150, 200, 255);
        public static readonly Color32 TrafficIsland = new Color32(120, 220, 200, 255);
        public static readonly Color32 Tram = new Color32(255, 200, 0, 255); // saturated amber: the tram railway is meant to stand out
        public static readonly Color32 Meadow = new Color32(70, 130, 70, 255);
        public static readonly Color32 Water = new Color32(40, 90, 170, 255);
        public static readonly Color32 BridgeSidewalk = new Color32(255, 170, 60, 255);
        public static readonly Color32 Building = new Color32(150, 55, 55, 255);

        /// <summary>Lookup table indexed by the cell value as a byte ((byte)(sbyte)v).</summary>
        public static Color32[] BuildLut()
        {
            var lut = new Color32[256];
            for (int i = 0; i < 256; i++) lut[i] = ColorOf((sbyte)(byte)i);
            return lut;
        }

        public static Color32 ColorOf(sbyte value)
        {
            if (value < 0) return NoData;
            switch ((byte)value)
            {
                case ZoneCode.Ground: return Ground;
                case ZoneCode.Street: return Street;
                case ZoneCode.Sidewalk: return Sidewalk;
                case ZoneCode.CrosswalkMarked: return CrosswalkMarked;
                case ZoneCode.CrosswalkUnmarked: return CrosswalkUnmarked;
                case ZoneCode.TrafficIsland: return TrafficIsland;
                case ZoneCode.Tram: return Tram;
                case ZoneCode.Meadow: return Meadow;
                case ZoneCode.Water: return Water;
                case ZoneCode.BridgeSidewalk: return BridgeSidewalk;
                case ZoneCode.Building: return Building;
                default: return NoData; // NoData itself, negative and unknown codes
            }
        }

        /// <summary>
        /// Writes one pixel per cell, without allocating. OccupancyGrid row 0 is the lowest y and Unity texture row 0 is the
        /// bottom row, so the data maps 1:1. Pixels beyond the data get the no-data colour.
        /// </summary>
        public static void Fill(sbyte[] cells, Color32[] lut, NativeArray<Color32> pixels)
        {
            int n = Math.Min(cells.Length, pixels.Length);
            for (int i = 0; i < n; i++) pixels[i] = lut[(byte)cells[i]];
            for (int i = n; i < pixels.Length; i++) pixels[i] = NoData;
        }
    }

    /// <summary>Minimap view bounds from a grid's placement.</summary>
    public static class GridBounds
    {
        /// <summary>
        /// Map-frame min/max of a grid with the given origin (lower-left corner of cell 0), size in cells and resolution (m/cell).
        /// Assumes yaw 0, which holds for the zone grids; a rotated grid would need its corners transformed.
        /// </summary>
        public static void FromGrid(double originX, double originY, uint width, uint height, float resolution,
            out Vector2 min, out Vector2 max)
        {
            min = new Vector2((float)originX, (float)originY);
            max = new Vector2((float)(originX + width * (double)resolution), (float)(originY + height * (double)resolution));
        }
    }
}
