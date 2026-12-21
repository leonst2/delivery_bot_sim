using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.Trams.Tests
{
    public class TramVisualLayoutTests
    {
        private const int Count = 5;

        private static List<TramBox> Boxes(int module, int count = Count)
        {
            var list = new List<TramBox>();
            TramVisualLayout.Boxes(module, count, list);
            return list;
        }

        [Test]
        public void Boxes_stay_within_the_collider_footprint_plus_the_overshoot()
        {
            const float hx = 0.5f * TramVisualLayout.BodyWidth + TramVisualLayout.Overshoot;
            const float hz = 0.5f * TramVisualLayout.ColliderLength + TramVisualLayout.Overshoot;
            for (int m = 0; m < Count; m++)
            {
                foreach (TramBox b in Boxes(m))
                {
                    Assert.LessOrEqual(Mathf.Abs(b.Min.x), hx + 1e-4f, $"module {m} min x");
                    Assert.LessOrEqual(Mathf.Abs(b.Max.x), hx + 1e-4f, $"module {m} max x");
                    Assert.GreaterOrEqual(b.Min.y, -1e-4f, $"module {m} min y");
                    Assert.GreaterOrEqual(b.Min.z, -TramVisualLayout.ColliderLength * 0.5f - TramVisualLayout.BellowsReach - 1e-4f);
                    Assert.LessOrEqual(b.Max.z, hz + 1e-4f, $"module {m} max z");
                }
            }
        }

        [Test]
        public void Only_bellows_reach_past_the_rear_end_and_by_at_most_the_bellows_reach()
        {
            float end = 0.5f * TramVisualLayout.ModuleLength(1);
            int past = 0;
            foreach (TramBox b in Boxes(1))
            {
                if (b.Min.z < -end - 1e-4f)
                {
                    past++;
                    Assert.AreEqual(TramMaterialSlot.Dark, b.Slot);
                    Assert.LessOrEqual(-end - b.Min.z, TramVisualLayout.BellowsReach + 1e-4f);
                }
            }
            Assert.AreEqual(1, past);
        }

        [Test]
        public void Height_table_is_pinned()
        {
            for (int m = 0; m < Count; m++)
            {
                float top = 0f;
                foreach (TramBox b in Boxes(m)) top = Mathf.Max(top, b.Max.y);
                float expected = m == TramVisualLayout.PantographModule(Count) ? TramVisualLayout.PantographTop : TramVisualLayout.RoofUnitTop;
                Assert.AreEqual(expected, top, 1e-4f, $"module {m}");
            }
            Assert.AreEqual(3.4f, TramVisualLayout.BodyHeight);
            Assert.AreEqual(4.2f, TramVisualLayout.PantographTop);
        }

        [Test]
        public void Exactly_one_module_carries_the_pantograph()
        {
            int withPantograph = 0;
            for (int m = 0; m < Count; m++)
            {
                bool has = false;
                foreach (TramBox b in Boxes(m)) if (b.Max.y > TramVisualLayout.RoofUnitTop + 1e-4f) has = true;
                if (has) withPantograph++;
            }
            Assert.AreEqual(1, withPantograph);
        }

        [Test]
        public void Head_and_tail_differ_from_middle_modules()
        {
            // Middle modules 1 and 3 look alike (the pantograph is on module 2).
            Assert.AreEqual(Boxes(1).Count, Boxes(3).Count);
            Assert.AreNotEqual(Boxes(1).Count, Boxes(0).Count);   // the head has a nose
            Assert.AreNotEqual(Boxes(1)[0].Size.z, Boxes(4)[0].Size.z);   // the tail body is shortened by its cap
        }

        [Test]
        public void Head_has_a_nose_that_is_narrower_and_shorter_than_the_body()
        {
            List<TramBox> head = Boxes(0);
            TramBox body = head[0];
            TramBox nose = head[1];
            Assert.Less(nose.Size.x, body.Size.x);
            Assert.Less(nose.Size.y, body.Size.y);
            Assert.AreEqual(0.5f * TramVisualLayout.HeadLength, nose.Max.z, 1e-4f);
            Assert.AreEqual(nose.Min.z, body.Max.z, 1e-4f);
        }

        [Test]
        public void Tail_has_a_cap_on_the_rear_and_no_bellows()
        {
            List<TramBox> tail = Boxes(Count - 1);
            float end = 0.5f * TramVisualLayout.MiddleLength;
            bool cap = false;
            foreach (TramBox b in tail)
            {
                Assert.GreaterOrEqual(b.Min.z, -end - 1e-4f, "nothing behind the tail end");
                if (b.Slot == TramMaterialSlot.Body && b.Min.z < -end + 1e-4f) cap = true;
            }
            Assert.IsTrue(cap);
        }

        [Test]
        public void Every_module_but_the_last_has_bellows()
        {
            for (int m = 0; m < Count; m++)
            {
                float end = 0.5f * TramVisualLayout.ModuleLength(m);
                bool bellows = false;
                foreach (TramBox b in Boxes(m)) if (b.Min.z < -end - 1e-4f) bellows = true;
                Assert.AreEqual(m != Count - 1, bellows, $"module {m}");
            }
        }

        [Test]
        public void Four_skirts_and_two_roof_units_per_module()
        {
            int skirts = 0, roofUnits = 0;
            foreach (TramBox b in Boxes(1))
            {
                if (b.Slot == TramMaterialSlot.Dark && b.Size.x < 0.1f && b.Max.y < 1.5f) skirts++;
                if (b.Slot == TramMaterialSlot.Roof) roofUnits++;
            }
            Assert.AreEqual(4, skirts);
            Assert.AreEqual(2, roofUnits);
        }

        [Test]
        public void The_layout_is_deterministic()
        {
            for (int m = 0; m < Count; m++)
            {
                List<TramBox> a = Boxes(m), b = Boxes(m);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.AreEqual(a[i].Center, b[i].Center);
                    Assert.AreEqual(a[i].Size, b[i].Size);
                    Assert.AreEqual(a[i].Slot, b[i].Slot);
                }
            }
        }

        [Test]
        public void Body_uv_maps_one_module_side_to_the_unit_square()
        {
            const float l = TramVisualLayout.ColliderLength;
            Vector2 a = TramVisualLayout.Uv(new Vector3(1.2f, 0f, -0.5f * l), Vector3.right, TramMaterialSlot.Body);
            Vector2 b = TramVisualLayout.Uv(new Vector3(1.2f, TramVisualLayout.BodyHeight, 0.5f * l), Vector3.right, TramMaterialSlot.Body);
            Assert.AreEqual(0f, a.x, 1e-5f);
            Assert.AreEqual(TramVisualLayout.BodyVInset, a.y, 1e-5f);
            Assert.AreEqual(1f, b.x, 1e-5f);
            Assert.AreEqual(1f - TramVisualLayout.BodyVInset, b.y, 1e-5f);
        }

        [Test]
        public void Collider_length_matches_the_placement_module_length()
        {
            Assert.AreEqual(TramPlacement.ModuleLength, TramVisualLayout.ColliderLength, 1e-9);
        }

        [Test]
        public void Roof_uv_is_metres_over_the_tile_size()
        {
            Vector2 uv = TramVisualLayout.Uv(new Vector3(2f, 3.4f, 4f), Vector3.up, TramMaterialSlot.Roof);
            Assert.AreEqual(2f / TramVisualLayout.RoofTileMetres, uv.x, 1e-5f);
            Assert.AreEqual(4f / TramVisualLayout.RoofTileMetres, uv.y, 1e-5f);
        }
    }
}
