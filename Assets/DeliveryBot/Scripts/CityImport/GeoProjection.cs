using System;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using UnityEngine;

namespace DeliveryBot.CityImport
{
    /// <summary>A point in the ROS map frame (x east, y north), metres, double precision.</summary>
    public readonly struct MapPoint
    {
        public readonly double X;
        public readonly double Y;

        public MapPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Local equirectangular projection around an origin: map x = east, y = north, in metres. The map frame is
    /// ENU, which is the FLU frame of the sim's map (origin = Unity world origin).
    /// <para>
    /// Metres per degree at the origin latitude phi (WGS84 series, NIMA TR8350.2):
    /// lat: 111132.92 - 559.82 cos(2 phi) + 1.175 cos(4 phi) - 0.0023 cos(6 phi);
    /// lon: 111412.84 cos(phi) - 93.5 cos(3 phi) + 0.118 cos(5 phi).
    /// x = (lon - lon0) * mPerDegLon, y = (lat - lat0) * mPerDegLat.
    /// </para>
    /// <para>
    /// The error grows with x*y*tan(phi)/R (lon scale drift away from the origin latitude): about 8 mm at the
    /// corner of a 620 x 290 m section at 48 degrees, below 1 cm within 600 m of the origin; it is about 0.1 m at 2 km.
    /// Far-away geometry (ways reaching past the bbox) is therefore only approximately placed and should be clipped.
    /// </para>
    /// Map to Unity goes only through ROS-TCP-Connector (<see cref="ToUnity"/> / <see cref="FromUnity"/>).
    /// </summary>
    public sealed class GeoProjection
    {
        public double OriginLat { get; }
        public double OriginLon { get; }
        public double MetersPerDegreeLat { get; }
        public double MetersPerDegreeLon { get; }

        public GeoProjection(double originLat, double originLon)
        {
            OriginLat = originLat;
            OriginLon = originLon;
            double phi = originLat * Math.PI / 180.0;
            MetersPerDegreeLat = 111132.92 - 559.82 * Math.Cos(2 * phi) + 1.175 * Math.Cos(4 * phi)
                - 0.0023 * Math.Cos(6 * phi);
            MetersPerDegreeLon = 111412.84 * Math.Cos(phi) - 93.5 * Math.Cos(3 * phi) + 0.118 * Math.Cos(5 * phi);
        }

        public MapPoint ToMap(double lat, double lon)
        {
            return new MapPoint((lon - OriginLon) * MetersPerDegreeLon, (lat - OriginLat) * MetersPerDegreeLat);
        }

        public void ToLatLon(MapPoint point, out double lat, out double lon)
        {
            lat = OriginLat + point.Y / MetersPerDegreeLat;
            lon = OriginLon + point.X / MetersPerDegreeLon;
        }

        /// <summary>Map frame (x east, y north, z up) to Unity world, via FLU.</summary>
        public static Vector3 ToUnity(MapPoint point, float z = 0f)
        {
            return new Vector3<FLU>((float)point.X, (float)point.Y, z).toUnity;
        }

        /// <summary>Unity world to a map point (height is dropped).</summary>
        public static MapPoint FromUnity(Vector3 unity)
        {
            Vector3<FLU> flu = unity.To<FLU>();
            return new MapPoint(flu.x, flu.y);
        }
    }
}
