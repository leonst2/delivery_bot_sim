using System;
using NUnit.Framework;
using UnityEngine;

namespace DeliveryBot.CityImport.Tests
{
    public class GeoProjectionTests
    {
        private const double Lat0 = 48.3665;
        private const double Lon0 = 10.8985;
        private const double A = 6378137.0;
        private const double E2 = 0.00669437999014;

        private static double Rad(double deg) { return deg * Math.PI / 180.0; }

        // Meridian arc length between two latitudes, integrated with the WGS84 meridional radius (Simpson).
        private static double MeridianArc(double latA, double latB)
        {
            const int n = 200;
            double h = (Rad(latB) - Rad(latA)) / n;
            double sum = 0;
            for (int i = 0; i <= n; i++)
            {
                double phi = Rad(latA) + i * h;
                double s = Math.Sin(phi);
                double m = A * (1 - E2) / Math.Pow(1 - E2 * s * s, 1.5);
                sum += m * (i == 0 || i == n ? 1 : i % 2 == 1 ? 4 : 2);
            }
            return sum * h / 3.0;
        }

        // Length of a parallel arc: N cos(phi) dLambda.
        private static double ParallelArc(double lat, double dLonDeg)
        {
            double phi = Rad(lat);
            double n = A / Math.Sqrt(1 - E2 * Math.Sin(phi) * Math.Sin(phi));
            return n * Math.Cos(phi) * Rad(dLonDeg);
        }

        private static double Haversine(double lat1, double lon1, double lat2, double lon2)
        {
            const double r = 6371008.8;
            double dLat = Rad(lat2 - lat1);
            double dLon = Rad(lon2 - lon1);
            double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * r * Math.Asin(Math.Sqrt(h));
        }

        [Test]
        public void NorthSouthDistance_MatchesEllipsoidWithinOneCentimetre()
        {
            var projection = new GeoProjection(Lat0, Lon0);
            double lat = Lat0 + 0.0054;   // about 600 m
            MapPoint p = projection.ToMap(lat, Lon0);
            Assert.AreEqual(MeridianArc(Lat0, lat), p.Y, 0.01);
            Assert.AreEqual(0.0, p.X, 1e-9);
        }

        [Test]
        public void EastWestDistance_MatchesEllipsoidWithinOneCentimetre()
        {
            var projection = new GeoProjection(Lat0, Lon0);
            double lon = Lon0 + 0.008;    // about 600 m
            MapPoint p = projection.ToMap(Lat0, lon);
            Assert.AreEqual(ParallelArc(Lat0, 0.008), p.X, 0.01);
            Assert.AreEqual(0.0, p.Y, 1e-9);
        }

        [Test]
        public void Diagonal_AgreesWithHaversineWithinSphereModelError()
        {
            var projection = new GeoProjection(Lat0, Lon0);
            double lat = Lat0 + 0.0054;
            double lon = Lon0 + 0.008;
            MapPoint p = projection.ToMap(lat, lon);
            double planar = Math.Sqrt(p.X * p.X + p.Y * p.Y);
            double sphere = Haversine(Lat0, Lon0, lat, lon);
            Assert.AreEqual(sphere, planar, sphere * 0.005);
            Assert.That(planar, Is.InRange(800.0, 900.0));
        }

        [Test]
        public void ToMapToLatLon_RoundTrips()
        {
            var projection = new GeoProjection(Lat0, Lon0);
            MapPoint p = projection.ToMap(48.3689, 10.9021);
            projection.ToLatLon(p, out double lat, out double lon);
            Assert.AreEqual(48.3689, lat, 1e-10);
            Assert.AreEqual(10.9021, lon, 1e-10);
        }

        [Test]
        public void MapAxes_EastIsXNorthIsY()
        {
            var projection = new GeoProjection(Lat0, Lon0);
            MapPoint east = projection.ToMap(Lat0, Lon0 + 0.001);
            MapPoint north = projection.ToMap(Lat0 + 0.001, Lon0);
            Assert.Greater(east.X, 0);
            Assert.Greater(north.Y, 0);
        }

        [Test]
        public void ToUnity_MapXIsPlusZ_MapYIsMinusX()
        {
            // FLU to Unity RUF: forward (map x, east) = +Z, left (map y, north) = -X, up = +Y.
            Vector3 east = GeoProjection.ToUnity(new MapPoint(10, 0));
            Assert.AreEqual(10f, east.z, 1e-4f);
            Assert.AreEqual(0f, east.x, 1e-4f);
            Vector3 north = GeoProjection.ToUnity(new MapPoint(0, 5));
            Assert.AreEqual(-5f, north.x, 1e-4f);
            Assert.AreEqual(0f, north.z, 1e-4f);
            Vector3 up = GeoProjection.ToUnity(new MapPoint(0, 0), 3f);
            Assert.AreEqual(3f, up.y, 1e-4f);
        }

        [Test]
        public void FromUnity_InvertsToUnity()
        {
            var original = new MapPoint(123.5, -47.25);
            MapPoint back = GeoProjection.FromUnity(GeoProjection.ToUnity(original, 2f));
            Assert.AreEqual(original.X, back.X, 1e-3);
            Assert.AreEqual(original.Y, back.Y, 1e-3);
            MapPoint fromUnity = GeoProjection.FromUnity(new Vector3(-5f, 9f, 10f));
            Assert.AreEqual(10.0, fromUnity.X, 1e-4);
            Assert.AreEqual(5.0, fromUnity.Y, 1e-4);
        }
    }
}
