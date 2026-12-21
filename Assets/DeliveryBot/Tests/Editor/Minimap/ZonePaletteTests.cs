using System.Collections.Generic;
using DeliveryBot.CityImport;
using DeliveryBot.Minimap;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;

namespace DeliveryBot.Minimap.Tests
{
    public class ZonePaletteTests
    {
        static readonly byte[] DefinedCodes =
        {
            ZoneCode.Ground, ZoneCode.Street, ZoneCode.Sidewalk, ZoneCode.CrosswalkMarked, ZoneCode.CrosswalkUnmarked,
            ZoneCode.TrafficIsland, ZoneCode.Tram, ZoneCode.Meadow, ZoneCode.Water, ZoneCode.BridgeSidewalk, ZoneCode.Building,
        };

        [Test]
        public void DefinedCodes_HaveDistinctOpaqueColors_DifferentFromNoData()
        {
            var seen = new HashSet<Color32>();
            foreach (byte code in DefinedCodes)
            {
                Color32 c = ZonePalette.ColorOf((sbyte)code);
                Assert.That(c.a, Is.EqualTo(255), $"code {code} must be opaque");
                Assert.That(c, Is.Not.EqualTo(ZonePalette.NoData), $"code {code} must differ from no-data");
                Assert.That(seen.Add(c), Is.True, $"code {code} duplicates another colour");
            }
            Assert.That(ZonePalette.NoData.a, Is.EqualTo(255));
        }

        [Test]
        public void TramColor_IsSaturatedAmberAndFarFromEveryOtherCode()
        {
            Color32 tram = ZonePalette.Tram;
            Assert.That(tram.r, Is.GreaterThanOrEqualTo(240));
            Assert.That(tram.b, Is.LessThanOrEqualTo(20), "saturated: no blue");
            foreach (byte code in DefinedCodes)
            {
                if (code == ZoneCode.Tram) continue;
                Assert.That(Distance(tram, ZonePalette.ColorOf((sbyte)code)), Is.GreaterThanOrEqualTo(60.0),
                    $"tram colour too close to code {code}");
            }
            // The cyclist marker colour (MinimapMarkerGraphic.cyclistColor, 1, 0.55, 0.05) is drawn over the zones.
            Assert.That(Distance(tram, new Color32(255, 140, 13, 255)), Is.GreaterThanOrEqualTo(55.0));
        }

        static double Distance(Color32 a, Color32 b)
        {
            double dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return System.Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        [Test]
        public void NoDataNegativeAndUnknownCodes_UseNoDataColor()
        {
            Assert.That(ZonePalette.ColorOf((sbyte)ZoneCode.NoData), Is.EqualTo(ZonePalette.NoData));
            Assert.That(ZonePalette.ColorOf(-1), Is.EqualTo(ZonePalette.NoData));
            Assert.That(ZonePalette.ColorOf(sbyte.MinValue), Is.EqualTo(ZonePalette.NoData));
            Assert.That(ZonePalette.ColorOf((sbyte)(ZoneCode.Building + 1)), Is.EqualTo(ZonePalette.NoData));
            Assert.That(ZonePalette.ColorOf(sbyte.MaxValue), Is.EqualTo(ZonePalette.NoData));
        }

        [Test]
        public void Lut_IndexedByByteValue_MatchesColorOf()
        {
            Color32[] lut = ZonePalette.BuildLut();
            Assert.That(lut.Length, Is.EqualTo(256));
            for (int v = sbyte.MinValue; v <= sbyte.MaxValue; v++)
            {
                sbyte s = (sbyte)v;
                Assert.That(lut[(byte)s], Is.EqualTo(ZonePalette.ColorOf(s)), $"value {v}");
            }
            // A negative sbyte must land on the high half of the table, not wrap to a defined code.
            sbyte minusOne = -1;
            Assert.That(lut[(byte)minusOne], Is.EqualTo(ZonePalette.NoData));
        }

        [Test]
        public void Fill_MapsCellsToPixelsOneToOne_InRowOrder()
        {
            // 2x2 grid, row 0 (lowest y) first.
            var cells = new sbyte[] { (sbyte)ZoneCode.Street, (sbyte)ZoneCode.Sidewalk, (sbyte)ZoneCode.Water, -1 };
            using var pixels = new NativeArray<Color32>(4, Allocator.Temp);
            ZonePalette.Fill(cells, ZonePalette.BuildLut(), pixels);
            Assert.That(pixels[0], Is.EqualTo(ZonePalette.Street));
            Assert.That(pixels[1], Is.EqualTo(ZonePalette.Sidewalk));
            Assert.That(pixels[2], Is.EqualTo(ZonePalette.Water));
            Assert.That(pixels[3], Is.EqualTo(ZonePalette.NoData));
        }

        [Test]
        public void Fill_ShortData_FillsRemainderWithNoData()
        {
            var cells = new sbyte[] { (sbyte)ZoneCode.Building, (sbyte)ZoneCode.Meadow };
            var pixels = new NativeArray<Color32>(5, Allocator.Temp);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(1, 2, 3, 4);
            ZonePalette.Fill(cells, ZonePalette.BuildLut(), pixels);
            Assert.That(pixels[0], Is.EqualTo(ZonePalette.Building));
            Assert.That(pixels[1], Is.EqualTo(ZonePalette.Meadow));
            for (int i = 2; i < 5; i++) Assert.That(pixels[i], Is.EqualTo(ZonePalette.NoData));
            pixels.Dispose();
        }

        [Test]
        public void Fill_LongData_IgnoresExtraCells()
        {
            var cells = new sbyte[] { (sbyte)ZoneCode.Street, (sbyte)ZoneCode.Street, (sbyte)ZoneCode.Street };
            using var pixels = new NativeArray<Color32>(2, Allocator.Temp);
            ZonePalette.Fill(cells, ZonePalette.BuildLut(), pixels);
            Assert.That(pixels[1], Is.EqualTo(ZonePalette.Street));
        }

        [Test]
        public void GridBounds_NonZeroOriginAndResolution()
        {
            GridBounds.FromGrid(-120.5, 30.25, 400, 200, 0.25f, out Vector2 min, out Vector2 max);
            Assert.That(min.x, Is.EqualTo(-120.5f).Within(1e-4f));
            Assert.That(min.y, Is.EqualTo(30.25f).Within(1e-4f));
            Assert.That(max.x, Is.EqualTo(-20.5f).Within(1e-4f));
            Assert.That(max.y, Is.EqualTo(80.25f).Within(1e-4f));
        }
    }
}
