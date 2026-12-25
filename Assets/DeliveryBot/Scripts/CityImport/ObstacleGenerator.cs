using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeliveryBot.CityImport
{
    /// <summary>
    /// Sizes and tag rules of the generated obstacles (one place, so the table is easy to change). All lengths in metres.
    /// </summary>
    public static class ObstacleRules
    {
        /// <summary>Everything whose top lies above this gets a collider (the occupancy band starts at 0.08 m; kerbs are lower).</summary>
        public const double ColliderMinTop = 0.08;

        // Buildings. Height: height tag, else building:levels x LevelHeight, else DefaultBuildingHeight.
        // roof:levels / roof:height are not added (the outline height is enough for the map and the LiDAR).
        public const double LevelHeight = 3.0;
        public const double DefaultBuildingHeight = 10.0;
        public const double MaxBuildingHeight = 300.0;
        public const double RoofSlabThickness = 0.3;
        public const double RoofSlabBase = 3.0;
        /// <summary>Building fill slab (collider only): thickness, and the top of the 0.08-0.6 m obstacle band. A walled
        /// building whose base is at or above the band top gets no fill.</summary>
        public const double BuildingFillThickness = 0.3;
        public const double ObstacleBandTop = 0.6;

        // Trees.
        public const double TrunkRadius = 0.15;
        public const double TrunkHeight = 3.0;
        public const double CrownBase = 3.0;
        public const double CrownTop = 7.0;
        public const double CrownRadius = 2.0;
        public const double TreeRowSpacing = 8.0;
        public const int CircleSides = 8;

        // Line barriers: thickness and default height.
        public const double WallThickness = 0.3;
        public const double WallHeight = 1.5;
        public const double FenceThickness = 0.05;
        public const double FenceHeight = 1.2;
        public const double HedgeThickness = 0.8;
        public const double HedgeHeight = 1.2;
        public const double MinBarrierHeight = 0.1;
        public const double MaxBarrierHeight = 10.0;

        /// <summary>Tolerance for border edges and degenerate walls, and the margin around the section when clipping lines (stroke half width plus this).</summary>
        public const double GeometryEpsilon = 1e-6;

        public const double ClipMargin = 1.0;

        /// <summary>A tree crown is shrunk to stay this far (m) from a building.</summary>
        public const double CrownBuildingClearance = 0.05;
        /// <summary>A shrunk crown below this radius (m) is dropped; its trunk stays.</summary>
        public const double MinCrownRadius = 0.5;

        // Point barriers. Gates (node and line) and lift gates are passable openings and are skipped.
        public const double BollardSize = 0.2;
        public const double PointBarrierSize = 0.4;
        public const double PointBarrierHeight = 1.0;

        // Furniture (x = map east-west, y = north-south: nothing in OSM gives an orientation, so boxes are axis-aligned).
        public const double PoleDiameter = 0.2;
        public const double PoleHeight = 5.0;

        // Steps.
        public const double StepsHeight = 0.3;

        // Bridge railings.
        public const double RailingThickness = 0.05;

        // Cutting walls: parapet along the outline of a ground hole where no deck spans it (top above the 0.6 m band).
        public const double CuttingWallThickness = 0.2;
        public const double CuttingWallHeight = 1.0;
        public const double CuttingWallSampleStep = 0.5;

        // Mask barrier: collider box on included ground along the border of the area mask. Its top (0.5 m) lies inside the export's
        // 0.08-0.6 m obstacle band and above the chassis underside, so the robot cannot drive over it and the map shows it as occupied.
        public const double MaskBarrierThickness = 0.2;
        public const double MaskBarrierHeight = 0.5;

        /// <summary>Furniture boxes by amenity value: kind, size along x, size along y, height.</summary>
        public static readonly IReadOnlyDictionary<string, KeyValuePair<string, double[]>> FurnitureBoxes =
            new Dictionary<string, KeyValuePair<string, double[]>>
            {
                { "bench", new KeyValuePair<string, double[]>("bench", new[] { 1.6, 0.6, 0.5 }) },
                { "waste_basket", new KeyValuePair<string, double[]>("waste-basket", new[] { 0.4, 0.4, 0.9 }) },
                { "bicycle_parking", new KeyValuePair<string, double[]>("bicycle-parking", new[] { 1.5, 0.6, 1.0 }) },
                { "vending_machine", new KeyValuePair<string, double[]>("vending-machine", new[] { 1.0, 0.8, 1.8 }) },
                { "post_box", new KeyValuePair<string, double[]>("post-box", new[] { 0.5, 0.5, 1.2 }) },
            };

        /// <summary>
        /// Height of a building: the height tag ("12", "12 m", "12.5"), else building:levels x 3 m, else 10 m.
        /// <paramref name="source"/> is "height", "levels" or "default".
        /// </summary>
        public static double BuildingHeight(OsmElement element, out string source)
        {
            if (SurfaceRules.TryParseMetres(element.Tag("height"), out double h))
            {
                source = "height";
                return Math.Min(MaxBuildingHeight, h);
            }
            if (TryParsePositive(element.Tag("building:levels"), out double levels))
            {
                source = "levels";
                return Math.Min(MaxBuildingHeight, levels * LevelHeight);
            }
            source = "default";
            return DefaultBuildingHeight;
        }

        /// <summary>Base height of a building (min_height, else building:min_level x 3 m, else 0).</summary>
        public static double BuildingBase(OsmElement element)
        {
            if (SurfaceRules.TryParseMetres(element.Tag("min_height"), out double b))
            {
                return Math.Min(MaxBuildingHeight, b);
            }
            if (TryParsePositive(element.Tag("building:min_level"), out double levels))
            {
                return Math.Min(MaxBuildingHeight, levels * LevelHeight);
            }
            return 0.0;
        }

        /// <summary>The height tag of a barrier clamped to 0.1 to 10 m, else the default.</summary>
        public static double BarrierHeight(OsmElement element, double fallback)
        {
            if (SurfaceRules.TryParseMetres(element.Tag("height"), out double h))
            {
                return Math.Min(MaxBarrierHeight, Math.Max(MinBarrierHeight, h));
            }
            return fallback;
        }

        private static bool TryParsePositive(string text, out double value)
        {
            value = 0;
            return !string.IsNullOrWhiteSpace(text)
                && double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && value > 0 && !double.IsInfinity(value);
        }
    }

    /// <summary>
    /// One generated obstacle: a prism from <see cref="BaseHeight"/> to <see cref="TopHeight"/> over
    /// <see cref="Polygon"/> (map coordinates, doubles, z up). The top face is <see cref="Mesh"/> (counter-clockwise
    /// from above, at <see cref="TopHeight"/>); <see cref="SideWalls"/> follow the <see cref="SideWall"/> convention
    /// (outside on the right of A to B, so courtyard edges of a building face into the courtyard). T10 builds the
    /// Unity mesh from it (and fixes the winding for FLU).
    /// </summary>
    public sealed class ObstaclePiece
    {
        public CityClass Class { get; set; }

        /// <summary>"building", "building-fill" (collider-only interior slab), "building-roof", "tree-trunk", "tree-crown", "wall", "fence", "hedge", "bollard",
        /// "barrier-post", "bench", "waste-basket", "bicycle-parking", "vending-machine", "post-box", "street-lamp", "steps",
        /// "bridge-railing", "cutting-wall" (parapet along a cutting without a deck), "mask-barrier" (low collider box along the border of the area mask).</summary>
        public string Kind { get; set; }

        /// <summary>Source element ("way/12"); a railing uses the key of its bridge way, a cutting wall the key of its outline,
        /// the mask barrier the fixed key "mask-border".</summary>
        public string OsmKey { get; set; }

        /// <summary>Buildings only: "height", "levels" or "default" (where the height came from); else null.</summary>
        public string HeightSource { get; set; }

        public double BaseHeight { get; set; }
        public double TopHeight { get; set; }

        /// <summary>False for tree crowns (visual only) and anything not above the 0.08 m band.</summary>
        public bool HasCollider { get; set; }

        /// <summary>Roof slabs hang free: T10 should also build the underside (the piece has no walls). Their collider is above
        /// the 0.6 m obstacle band unless min_height is lower, so they are not a wall in the map.</summary>
        public bool HasUnderside { get; set; }

        /// <summary>Chunk (relative row, col) of the bounds centre, like <see cref="SurfacePiece"/>.</summary>
        public int Row { get; set; }
        public int Col { get; set; }

        public MapRect Bounds { get; set; }

        /// <summary>Footprint clipped to the section (outer counter-clockwise, holes clockwise).</summary>
        public MapPolygon Polygon { get; set; }

        public TriangleMesh Mesh { get; set; }
        public List<SideWall> SideWalls { get; } = new List<SideWall>();
    }

    /// <summary>Output of <see cref="ObstacleGenerator.Generate"/>. Order is deterministic.</summary>
    public sealed class ObstacleResult
    {
        public List<ObstaclePiece> Pieces { get; } = new List<ObstaclePiece>();

        /// <summary>Footprints that could not be triangulated (dropped) and other unusable input, one line each.</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>Elements deliberately not built, counted by reason ("barrier:kerb", "building:part", ...), sorted by reason.</summary>
        public SortedDictionary<string, int> Skipped { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public int DroppedPolygons { get; set; }

        public int Count(string kind)
        {
            int n = 0;
            foreach (ObstaclePiece p in Pieces) { if (p.Kind == kind) { n++; } }
            return n;
        }

        public int TriangleCount
        {
            get
            {
                int n = 0;
                foreach (ObstaclePiece p in Pieces) { n += p.Mesh.TriangleCount; }
                return n;
            }
        }
    }

    /// <summary>
    /// Builds the obstacles (buildings, trees, barriers, furniture, steps, bridge railings) from a classified OSM
    /// snapshot, in map coordinates, without Unity objects. Only the section of the grid is generated: lines are clipped
    /// to it, polygons are cut at its border (walls on the cut are left out). Pieces are not cut at chunk borders.
    /// <para>Rules (see <see cref="ObstacleRules"/>): buildings are the outer ring minus holes, extruded from min_height to
    /// height (levels x 3 m, 10 m); roofs (building=roof, building:part=roof) are 0.3 m slabs at 3 m (or min_height) without
    /// walls; <c>building:part</c> elements without their own <c>building</c> tag are skipped (the outline carries the height,
    /// no double extrusion), building=bridge never gets here (class Bridge: the decks come from the streets). Trees:
    /// natural=tree nodes get a 0.3 m octagonal trunk (0 to 3 m, collider) and a crown (3 to 7 m, r 2 m, no collider);
    /// tree_row lines get trees every 8 m from their start; wood, scrub, shrub and forest make nothing. Barriers: kerbs are
    /// skipped (drivable), walls, fences and hedges are thin prisms along the line, point barriers small boxes; gates and lift gates are passable openings and make nothing.
    /// Furniture nodes are axis-aligned boxes or poles (lamps); steps are the buffered line raised 0.3 m. Railings come from
    /// <see cref="SurfaceResult.Railings"/>. Order: buildings, vegetation, barriers, furniture, steps, railings, each in
    /// element order (nodes, ways, relations, ascending id).</para>
    /// </summary>
    public static class ObstacleGenerator
    {
        /// <param name="surfaces">The surface result of the same section (for the bridge railings); null builds none.</param>
        public static ObstacleResult Generate(OsmData data, CityClassification classification, GeoProjection projection,
            ChunkGrid grid, SurfaceResult surfaces = null)
        {
            return new Builder(data, classification, projection, grid).Run(surfaces);
        }

        private struct Spec
        {
            public CityClass Class;
            public string Kind;
            public string Key;
            public string HeightSource;
            public double Base;
            public double Top;
            public bool Collider;
            public bool Walls;
            public bool Underside;
        }

        private sealed class Builder
        {
            private readonly OsmData data;
            private readonly CityClassification cls;
            private readonly GeoProjection projection;
            private readonly ChunkGrid grid;
            private readonly MapRect section;
            private readonly ObstacleResult result = new ObstacleResult();
            private readonly Dictionary<long, MapPoint> nodePoints = new Dictionary<long, MapPoint>();
            private CutSet buildingCut;

            public Builder(OsmData data, CityClassification cls, GeoProjection projection, ChunkGrid grid)
            {
                this.data = data;
                this.cls = cls;
                this.projection = projection;
                this.grid = grid;
                section = grid.Section;
            }

            public ObstacleResult Run(SurfaceResult surfaces)
            {
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class == CityClass.Building) { BuildBuilding(ce.Element); }
                }
                PrepareBuildingCut();
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class == CityClass.Vegetation) { BuildVegetation(ce.Element); }
                }
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class == CityClass.Barrier) { BuildBarrier(ce.Element); }
                }
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class == CityClass.Furniture) { BuildFurniture(ce.Element); }
                }
                foreach (ClassifiedElement ce in cls.Elements)
                {
                    if (ce.Result.Class == CityClass.Steps) { BuildSteps(ce.Element); }
                }
                ResolveBarrierOverlaps();
                if (surfaces != null)
                {
                    BuildRailings(surfaces);
                    BuildCuttingWalls(surfaces);
                }
                if (grid.Mask != null)
                {
                    BuildMaskBarrier();
                }
                return result;
            }

            // ------------------------------------------------------------------ geometry access

            private bool Node(long id, out MapPoint p)
            {
                if (nodePoints.TryGetValue(id, out p))
                {
                    return true;
                }
                if (!data.TryGetNode(id, out OsmNode node))
                {
                    return false;
                }
                p = projection.ToMap(node.Lat, node.Lon);
                nodePoints[id] = p;
                return true;
            }

            private List<MapPoint> WayLine(OsmWay way)
            {
                var points = new List<MapPoint>(way.NodeIds.Count);
                foreach (long id in way.NodeIds)
                {
                    if (Node(id, out MapPoint p)) { points.Add(p); }
                }
                return points;
            }

            private bool NodePoint(OsmElement element, out MapPoint p)
            {
                p = default(MapPoint);
                return element is OsmNode node && Node(node.Id, out p);
            }

            private void Skip(string reason)
            {
                result.Skipped.TryGetValue(reason, out int n);
                result.Skipped[reason] = n + 1;
            }

            private static string Tag(OsmElement e, string key)
            {
                return e.Tag(key);
            }

            // ------------------------------------------------------------------ shapes

            private static List<MapPoint> Circle(MapPoint c, double radius)
            {
                var ring = new List<MapPoint>(ObstacleRules.CircleSides);
                for (int i = 0; i < ObstacleRules.CircleSides; i++)
                {
                    double a = 2.0 * Math.PI * i / ObstacleRules.CircleSides;
                    ring.Add(new MapPoint(c.X + radius * Math.Cos(a), c.Y + radius * Math.Sin(a)));
                }
                return ring;
            }

            private static List<MapPoint> Box(MapPoint c, double sizeX, double sizeY)
            {
                double hx = sizeX * 0.5, hy = sizeY * 0.5;
                return new List<MapPoint>
                {
                    new MapPoint(c.X - hx, c.Y - hy),
                    new MapPoint(c.X + hx, c.Y - hy),
                    new MapPoint(c.X + hx, c.Y + hy),
                    new MapPoint(c.X - hx, c.Y + hy),
                };
            }

            // ------------------------------------------------------------------ piece creation

            /// <summary>Clips the footprint to the section, triangulates it and adds the piece. Null if nothing remains.</summary>
            private ObstaclePiece AddPolygon(MapPolygon polygon, Spec spec, IReadOnlyList<MapPoint> fallbackLine = null,
                double fallbackWidth = 0)
            {
                List<MapPoint> outer = PolygonClip.ClipToRect(polygon.Outer, section);
                List<MapPoint> cleaned = outer.Count >= 3 ? Triangulator.CleanRing(outer, true) : null;
                if (cleaned == null)
                {
                    return null;    // outside the section or no area left
                }
                var poly = new MapPolygon(cleaned);
                foreach (List<MapPoint> hole in polygon.Holes)
                {
                    bool inside = true;
                    bool outside = true;
                    foreach (MapPoint p in hole)
                    {
                        if (section.Contains(p)) { outside = false; } else { inside = false; }
                    }
                    if (inside)
                    {
                        List<MapPoint> h = Triangulator.CleanRing(hole, false);
                        if (h != null) { poly.Holes.Add(h); }
                    }
                    else if (!outside)
                    {
                        result.Problems.Add(spec.Key + ": a hole crosses the section border and was dropped");
                    }
                }

                if (grid.Mask != null)
                {
                    List<List<MapPoint>> maskPieces = grid.Mask.ClipPolygon(poly.Outer, out bool cutByMask);
                    if (maskPieces.Count == 0)
                    {
                        return null;    // outside the area mask
                    }
                    if (cutByMask)
                    {
                        return AddMasked(poly, maskPieces, spec, fallbackLine, fallbackWidth);
                    }
                }
                return AddPiece(poly, spec, fallbackLine, fallbackWidth, false);
            }

            /// <summary>
            /// A footprint that the area mask cut: one piece per mask rectangle it overlaps, in the mask's fixed order. A hole goes to
            /// the piece that holds it whole; a hole that crosses the mask border or a seam is dropped with a problem line. Edges on
            /// the cut get no wall. Returns the first piece that was built, or null.
            /// </summary>
            private ObstaclePiece AddMasked(MapPolygon poly, List<List<MapPoint>> maskPieces, Spec spec,
                IReadOnlyList<MapPoint> fallbackLine, double fallbackWidth)
            {
                var polys = new List<MapPolygon>(maskPieces.Count);
                foreach (List<MapPoint> ring in maskPieces)
                {
                    List<MapPoint> cleaned = Triangulator.CleanRing(ring, true);
                    if (cleaned != null) { polys.Add(new MapPolygon(cleaned)); }
                }
                foreach (List<MapPoint> hole in poly.Holes)
                {
                    List<List<MapPoint>> holeParts = grid.Mask.ClipPolygon(hole, out bool holeClipped);
                    if (holeParts.Count == 0)
                    {
                        continue;       // the hole lies outside the area
                    }
                    bool placed = false;
                    if (!holeClipped)
                    {
                        foreach (MapPolygon mp in polys)
                        {
                            bool all = true;
                            foreach (MapPoint p in hole) { if (!PolygonClip.PointInPolygon(p, mp.Outer)) { all = false; break; } }
                            if (all) { mp.Holes.Add(hole); placed = true; break; }
                        }
                    }
                    if (!placed)
                    {
                        result.Problems.Add(spec.Key + ": a hole crosses the mask border and was dropped");
                    }
                }
                ObstaclePiece first = null;
                foreach (MapPolygon mp in polys)
                {
                    ObstaclePiece placedPiece = AddPiece(mp, spec, fallbackLine, fallbackWidth, true);
                    if (first == null) { first = placedPiece; }
                }
                return first;
            }

            private ObstaclePiece AddPiece(MapPolygon poly, Spec spec, IReadOnlyList<MapPoint> fallbackLine, double fallbackWidth,
                bool maskCut)
            {
                TriangleMesh mesh = Triangulator.Triangulate(poly);
                if (!mesh.Success && fallbackLine != null)
                {
                    List<List<MapPoint>> pieces = LineBuffer.BufferPieces(fallbackLine, fallbackWidth);
                    var fan = new TriangleMesh();
                    if (pieces != null)
                    {
                        foreach (List<MapPoint> piece in pieces)
                        {
                            List<MapPoint> clipped = PolygonClip.ClipToRect(piece, section);
                            if (maskCut && clipped.Count >= 3)
                            {
                                // Keep the fan inside this mask piece's box, so neighbouring pieces do not overlap.
                                clipped = PolygonClip.ClipToRect(clipped, PolygonClip.Bounds(poly.Outer));
                            }
                            if (clipped.Count >= 3) { Triangulator.AppendConvexFan(clipped, fan); }
                        }
                    }
                    if (fan.Indices.Count > 0)
                    {
                        fan.Success = true;
                        mesh = fan;
                    }
                }
                if (!mesh.Success)
                {
                    result.DroppedPolygons++;
                    result.Problems.Add(spec.Key + " (" + spec.Kind + "): dropped, " + mesh.Problem);
                    return null;
                }

                var placed = new ObstaclePiece
                {
                    Class = spec.Class,
                    Kind = spec.Kind,
                    OsmKey = spec.Key,
                    HeightSource = spec.HeightSource,
                    BaseHeight = spec.Base,
                    TopHeight = spec.Top,
                    HasCollider = spec.Collider && spec.Top > ObstacleRules.ColliderMinTop,
                    HasUnderside = spec.Underside,
                    Polygon = poly,
                    Mesh = mesh,
                    Bounds = PolygonClip.Bounds(poly.Outer),
                };
                grid.ChunkOf(placed.Bounds.CenterX, placed.Bounds.CenterY, out int row, out int col);
                placed.Row = row;
                placed.Col = col;
                if (spec.Walls)
                {
                    AddWalls(placed.SideWalls, poly.Outer, spec.Base, spec.Top, maskCut);
                    foreach (List<MapPoint> hole in poly.Holes) { AddWalls(placed.SideWalls, hole, spec.Base, spec.Top, false); }
                }
                result.Pieces.Add(placed);
                if (buildingCut != null && IsLineKind(spec.Kind))
                {
                    if (!CutPiece(placed, buildingCut, "building"))
                    {
                        result.Pieces.RemoveAt(result.Pieces.Count - 1);
                        return null;
                    }
                }
                return placed;
            }

            // ------------------------------------------------------------------ overlaps

            private static bool IsLineKind(string kind)
            {
                return kind == "wall" || kind == "fence" || kind == "hedge" || kind == "steps";
            }

            /// <summary>Footprints of the solid buildings (their fill slabs), the cutter for lines and the test for points. Counts building-in-building pairs.</summary>
            private void PrepareBuildingCut()
            {
                var fills = new List<ObstaclePiece>();
                foreach (ObstaclePiece p in result.Pieces)
                {
                    if (p.Kind == "building-fill") { fills.Add(p); }
                }
                if (fills.Count == 0)
                {
                    return;
                }
                buildingCut = new CutSet();
                var sets = new List<CutSet>();
                foreach (ObstaclePiece p in fills)
                {
                    buildingCut.AddMesh(p.Mesh);
                    sets.Add(CutSet.FromMesh(p.Mesh));
                }
                for (int i = 0; i < fills.Count; i++)
                {
                    for (int j = i + 1; j < fills.Count; j++)
                    {
                        if (fills[i].OsmKey != fills[j].OsmKey && fills[i].Bounds.Intersects(fills[j].Bounds)
                            && sets[i].OverlapArea(fills[j].Mesh) > 0.01)
                        {
                            Skip("overlap:building-in-building");
                        }
                    }
                }
            }

            /// <summary>Cuts the piece's top and walls by the set. False if nothing of it remains (the caller removes it).</summary>
            private bool CutPiece(ObstaclePiece piece, CutSet cutter, string by)
            {
                TriangleMesh cutMesh = cutter.CutMesh(piece.Mesh);
                List<SideWall> walls = cutter.CutWalls(piece.SideWalls, out bool wallsChanged);
                if (cutMesh == null && !wallsChanged)
                {
                    return true;
                }
                if (cutMesh != null)
                {
                    if (cutMesh.Indices.Count == 0)
                    {
                        Skip("overlap:" + piece.Kind + "-removed-by-" + by);
                        return false;
                    }
                    piece.Mesh = cutMesh;
                    Skip("overlap:" + piece.Kind + "-cut-by-" + by);
                }
                piece.SideWalls.Clear();
                piece.SideWalls.AddRange(walls);
                return true;
            }

            /// <summary>
            /// Where two line obstacles (walls, fences, hedges, steps) overlap, the higher one stays whole and the lower
            /// one is cut; equal heights go by OSM key (ordinal), then by creation order.
            /// </summary>
            private void ResolveBarrierOverlaps()
            {
                var order = new List<int>();
                for (int i = 0; i < result.Pieces.Count; i++)
                {
                    if (IsLineKind(result.Pieces[i].Kind)) { order.Add(i); }
                }
                order.Sort((a, b) =>
                {
                    ObstaclePiece pa = result.Pieces[a], pb = result.Pieces[b];
                    int c = pb.TopHeight.CompareTo(pa.TopHeight);
                    if (c == 0) { c = string.CompareOrdinal(pa.OsmKey, pb.OsmKey); }
                    return c != 0 ? c : a.CompareTo(b);
                });
                var finals = new List<KeyValuePair<ObstaclePiece, CutSet>>();
                var removed = new HashSet<ObstaclePiece>();
                foreach (int i in order)
                {
                    ObstaclePiece piece = result.Pieces[i];
                    bool alive = true;
                    foreach (KeyValuePair<ObstaclePiece, CutSet> higher in finals)
                    {
                        if (piece.Bounds.Intersects(higher.Value.All) && !CutPiece(piece, higher.Value, "barrier"))
                        {
                            alive = false;
                            break;
                        }
                    }
                    if (alive) { finals.Add(new KeyValuePair<ObstaclePiece, CutSet>(piece, CutSet.FromMesh(piece.Mesh))); }
                    else { removed.Add(piece); }
                }
                if (removed.Count > 0)
                {
                    result.Pieces.RemoveAll(removed.Contains);
                }
            }

            private bool InBuilding(List<MapPoint> ring)
            {
                return buildingCut != null && buildingCut.OverlapArea(ring) > CutSet.MinOverlapArea;
            }

            private void AddWalls(List<SideWall> walls, List<MapPoint> ring, double bottom, double top, bool maskCut)
            {
                const double e = ObstacleRules.GeometryEpsilon;
                for (int i = 0; i < ring.Count; i++)
                {
                    MapPoint a = ring[i], b = ring[(i + 1) % ring.Count];
                    bool onBorder = (Math.Abs(a.X - section.MinX) < e && Math.Abs(b.X - section.MinX) < e)
                        || (Math.Abs(a.X - section.MaxX) < e && Math.Abs(b.X - section.MaxX) < e)
                        || (Math.Abs(a.Y - section.MinY) < e && Math.Abs(b.Y - section.MinY) < e)
                        || (Math.Abs(a.Y - section.MaxY) < e && Math.Abs(b.Y - section.MaxY) < e);
                    if (!onBorder && maskCut && grid.Mask.IsOnMaskCut(a, b))
                    {
                        onBorder = true;    // edge made by the mask clip, not by the building
                    }
                    if (!onBorder && LineBuffer.Distance(a, b) > ObstacleRules.GeometryEpsilon)
                    {
                        walls.Add(new SideWall(a, b, bottom, top));
                    }
                }
            }

            /// <summary>Buffers every part of a line that lies in the section (plus the stroke margin) and adds it.</summary>
            private void AddBuffered(IReadOnlyList<MapPoint> line, double width, Spec spec)
            {
                foreach (List<MapPoint> part in LineBuffer.ClipPolyline(line, section.Expand(width * 0.5 + ObstacleRules.ClipMargin)))
                {
                    List<MapPoint> ring = LineBuffer.Buffer(part, width);
                    if (ring == null)
                    {
                        continue;
                    }
                    AddPolygon(new MapPolygon(ring), spec, part, width);
                }
            }

            private Spec Make(CityClass c, string kind, string key, double bottom, double top, bool collider = true)
            {
                return new Spec { Class = c, Kind = kind, Key = key, Base = bottom, Top = top, Collider = collider, Walls = true };
            }

            // ------------------------------------------------------------------ buildings

            private List<MapPolygon> Footprints(OsmElement element)
            {
                var polygons = new List<MapPolygon>();
                if (element is OsmWay way)
                {
                    MapRing ring = RingAssembler.FromClosedWay(data, way, projection, true);
                    if (ring != null) { polygons.Add(new MapPolygon(new List<MapPoint>(ring.Points))); }
                }
                else if (element is OsmRelation relation && relation.Tag("type") == "multipolygon")
                {
                    RingSet rings = RingAssembler.Assemble(data, relation, projection);
                    foreach (string problem in rings.Problems) { result.Problems.Add(problem); }
                    var assigned = new bool[rings.Inners.Count];
                    foreach (MapRing outer in rings.Outers)
                    {
                        var polygon = new MapPolygon(new List<MapPoint>(outer.Points));
                        for (int i = 0; i < rings.Inners.Count; i++)
                        {
                            if (!assigned[i] && PolygonClip.PointInPolygon(rings.Inners[i].Points[0], outer.Points))
                            {
                                assigned[i] = true;
                                polygon.Holes.Add(new List<MapPoint>(rings.Inners[i].Points));
                            }
                        }
                        polygons.Add(polygon);
                    }
                }
                return polygons;
            }

            private void BuildBuilding(OsmElement element)
            {
                string building = Tag(element, "building");
                bool hasBuilding = building != null && building != "no";
                string part = Tag(element, "building:part");
                if (!hasBuilding && part != null && part != "no" && part != "roof")
                {
                    Skip("building:part");      // overlaps its outline, which carries the height
                    return;
                }
                if (building == "bridge")
                {
                    Skip("building:bridge");    // the deck comes from the streets
                    return;
                }
                if (element is OsmNode)
                {
                    Skip("building:node");
                    return;
                }
                bool roof = building == "roof" || part == "roof";

                List<MapPolygon> polygons = Footprints(element);
                if (polygons.Count == 0)
                {
                    Skip("building:no-footprint");
                    return;
                }

                Spec spec;
                if (roof)
                {
                    double baseZ = ObstacleRules.BuildingBase(element);
                    if (baseZ <= 0) { baseZ = ObstacleRules.RoofSlabBase; }
                    spec = Make(CityClass.Building, "building-roof", element.Key, baseZ, baseZ + ObstacleRules.RoofSlabThickness);
                    spec.Walls = false;
                    spec.Underside = true;
                }
                else
                {
                    double top = ObstacleRules.BuildingHeight(element, out string source);
                    double baseZ = ObstacleRules.BuildingBase(element);
                    if (baseZ >= top)
                    {
                        result.Problems.Add(element.Key + ": min height " + baseZ.ToString("0.##", CultureInfo.InvariantCulture)
                            + " m is not below height " + top.ToString("0.##", CultureInfo.InvariantCulture) + " m, base set to 0");
                        baseZ = 0;
                    }
                    spec = Make(CityClass.Building, "building", element.Key, baseZ, top);
                    spec.HeightSource = source;
                }
                foreach (MapPolygon polygon in polygons)
                {
                    AddPolygon(polygon, spec);
                }
                if (!roof && spec.Base < ObstacleRules.ObstacleBandTop)
                {
                    // A non-convex MeshCollider is only a shell, so the map would see a 1-cell outline. A thin collider-only slab
                    // over the footprint (courtyard holes stay open) makes the interior solid.
                    Spec fill = Make(CityClass.Building, "building-fill", element.Key, spec.Base,
                        Math.Min(spec.Top, spec.Base + ObstacleRules.BuildingFillThickness));
                    foreach (MapPolygon polygon in polygons)
                    {
                        AddPolygon(polygon, fill);
                    }
                }
            }

            // ------------------------------------------------------------------ vegetation

            private void BuildVegetation(OsmElement element)
            {
                string natural = Tag(element, "natural");
                if (natural == "tree" && element is OsmNode)
                {
                    if (NodePoint(element, out MapPoint p)) { AddTree(p, element.Key); }
                    return;
                }
                if (natural == "tree_row" && element is OsmWay way)
                {
                    List<MapPoint> line = WayLine(way);
                    double length = LineBuffer.Length(line);
                    MapRect near = section.Expand(ObstacleRules.CrownRadius);
                    foreach (MapPoint p in AlongLine(line, ObstacleRules.TreeRowSpacing))
                    {
                        if (near.Contains(p)) { AddTree(p, element.Key); }
                    }
                    if (length <= 0) { Skip("tree_row:degenerate"); }
                    return;
                }
                Skip("vegetation:" + (natural ?? Tag(element, "landuse") ?? "other") + (element is OsmNode ? ":node" : ""));
            }

            private void AddTree(MapPoint c, string key)
            {
                List<MapPoint> trunkRing = Circle(c, ObstacleRules.TrunkRadius);
                if (InBuilding(trunkRing))
                {
                    Skip("overlap:tree-in-building");      // trunk and crown dropped
                    return;
                }
                var trunk = Make(CityClass.Vegetation, "tree-trunk", key, 0.0, ObstacleRules.TrunkHeight);
                AddPolygon(new MapPolygon(trunkRing), trunk);
                double crownRadius = ObstacleRules.CrownRadius;
                if (buildingCut != null)
                {
                    // The crown is visual only: keep it clear of the building walls instead of letting it reach into them.
                    double reach = ObstacleRules.CrownRadius + ObstacleRules.CrownBuildingClearance;
                    double d = buildingCut.Distance(c, reach);
                    if (d < reach)
                    {
                        crownRadius = d - ObstacleRules.CrownBuildingClearance;
                        if (crownRadius < ObstacleRules.MinCrownRadius)
                        {
                            Skip("overlap:tree-crown-removed");
                            return;
                        }
                        Skip("overlap:tree-crown-shrunk");
                    }
                }
                var crown = Make(CityClass.Vegetation, "tree-crown", key, ObstacleRules.CrownBase, ObstacleRules.CrownTop, false);
                AddPolygon(new MapPolygon(Circle(c, crownRadius)), crown);
            }

            /// <summary>Points at 0, step, 2 step, ... along the line (the start included, the end only if it falls on a multiple).</summary>
            private static List<MapPoint> AlongLine(IReadOnlyList<MapPoint> line, double step)
            {
                var result = new List<MapPoint>();
                if (line.Count == 0)
                {
                    return result;
                }
                result.Add(line[0]);
                double next = step;
                double acc = 0;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    MapPoint a = line[i], b = line[i + 1];
                    double len = LineBuffer.Distance(a, b);
                    while (len > 0 && next <= acc + len + 1e-9)
                    {
                        double t = Math.Min(1.0, (next - acc) / len);
                        result.Add(new MapPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                        next += step;
                    }
                    acc += len;
                }
                return result;
            }

            // ------------------------------------------------------------------ barriers

            private void BuildBarrier(OsmElement element)
            {
                string barrier = Tag(element, "barrier");
                if (barrier == "kerb")
                {
                    Skip("barrier:kerb");       // 0.05 m, drivable: the sidewalk slab is the curb
                    return;
                }
                if (element is OsmNode)
                {
                    if (!NodePoint(element, out MapPoint p)) { return; }
                    switch (barrier)
                    {
                        case "wall": case "retaining_wall": case "city_wall": case "fence": case "hedge": case "guard_rail":
                        case "handrail": case "entrance":
                            Skip("barrier:" + barrier + ":node");
                            return;
                        case "gate": case "lift_gate":
                            Skip("barrier:" + barrier);     // passable opening
                            return;
                        case "bollard":
                            AddPoint(p, element, CityClass.Barrier, "bollard", ObstacleRules.BollardSize, ObstacleRules.BollardSize,
                                ObstacleRules.PointBarrierHeight);
                            return;
                        default:
                            AddPoint(p, element, CityClass.Barrier, "barrier-post", ObstacleRules.PointBarrierSize,
                                ObstacleRules.PointBarrierSize, ObstacleRules.PointBarrierHeight);
                            return;
                    }
                }
                if (!(element is OsmWay way))
                {
                    Skip("barrier:" + barrier + ":relation");
                    return;
                }
                string kind;
                double thickness, height;
                switch (barrier)
                {
                    case "wall": case "retaining_wall": case "city_wall":
                        kind = "wall";
                        thickness = ObstacleRules.WallThickness;
                        height = ObstacleRules.BarrierHeight(element, ObstacleRules.WallHeight);
                        break;
                    case "fence":
                        kind = "fence";
                        thickness = ObstacleRules.FenceThickness;
                        height = ObstacleRules.BarrierHeight(element, ObstacleRules.FenceHeight);
                        break;
                    case "hedge":
                        kind = "hedge";
                        thickness = ObstacleRules.HedgeThickness;
                        height = ObstacleRules.BarrierHeight(element, ObstacleRules.HedgeHeight);
                        break;
                    case "gate":
                        Skip("barrier:gate");           // passable opening (often across a service road)
                        return;
                    default:
                        Skip("barrier:" + barrier);
                        return;
                }
                AddBuffered(WayLine(way), thickness, Make(CityClass.Barrier, kind, element.Key, 0.0, height));
            }

            private void AddPoint(MapPoint c, OsmElement element, CityClass cityClass, string kind, double sizeX, double sizeY, double height)
            {
                List<MapPoint> box = Box(c, sizeX, sizeY);
                if (InBuilding(box))
                {
                    Skip("overlap:" + kind + "-in-building");
                    return;
                }
                AddPolygon(new MapPolygon(box), Make(cityClass, kind, element.Key, 0.0, height));
            }

            // ------------------------------------------------------------------ furniture

            private void BuildFurniture(OsmElement element)
            {
                if (!(element is OsmNode))
                {
                    Skip("furniture:" + (element is OsmWay ? "way" : "relation"));
                    return;
                }
                if (!NodePoint(element, out MapPoint p))
                {
                    return;
                }
                string amenity = Tag(element, "amenity");
                if (amenity != null && ObstacleRules.FurnitureBoxes.TryGetValue(amenity, out KeyValuePair<string, double[]> box))
                {
                    AddPoint(p, element, CityClass.Furniture, box.Key, box.Value[0], box.Value[1], box.Value[2]);
                    return;
                }
                if (Tag(element, "highway") == "street_lamp" || Tag(element, "power") == "pole")
                {
                    List<MapPoint> pole = Circle(p, ObstacleRules.PoleDiameter * 0.5);
                    if (InBuilding(pole))
                    {
                        Skip("overlap:street-lamp-in-building");
                        return;
                    }
                    AddPolygon(new MapPolygon(pole),
                        Make(CityClass.Furniture, "street-lamp", element.Key, 0.0, ObstacleRules.PoleHeight));
                    return;
                }
                Skip("furniture:" + (amenity ?? Tag(element, "highway") ?? Tag(element, "man_made") ?? Tag(element, "leisure")
                    ?? Tag(element, "emergency") ?? "other"));
            }

            // ------------------------------------------------------------------ steps and railings

            private void BuildSteps(OsmElement element)
            {
                if (!(element is OsmWay way))
                {
                    Skip("steps:not-a-way");
                    return;
                }
                AddBuffered(WayLine(way), SurfaceRules.SidewalkLineWidth(way),
                    Make(CityClass.Steps, "steps", element.Key, 0.0, ObstacleRules.StepsHeight));
            }

            /// <summary>
            /// A parapet ("cutting-wall", class Barrier, key = the outline way) along every stretch of a cutting outline that no deck
            /// covers, from the cutting floor to <see cref="ObstacleRules.CuttingWallHeight"/> above ground, so the map shows the edge
            /// as occupied. The outline is sampled every <see cref="ObstacleRules.CuttingWallSampleStep"/> m; a sample is covered when its
            /// midpoint lies inside a deck piece (bridge street or footway), and stretches on the section border get no wall.
            /// </summary>
            private void BuildCuttingWalls(SurfaceResult surfaces)
            {
                List<SurfacePiece> decks = null;
                foreach (SurfacePiece floor in surfaces.Pieces)
                {
                    if (floor.Kind != "cutting-floor" || floor.Polygon == null)
                    {
                        continue;
                    }
                    if (decks == null)
                    {
                        decks = new List<SurfacePiece>();
                        foreach (SurfacePiece piece in surfaces.Pieces)
                        {
                            if (piece.IsBridge && piece.Polygon != null) { decks.Add(piece); }
                        }
                    }
                    List<MapPoint> ring = floor.Polygon.Outer;
                    Spec spec = Make(CityClass.Barrier, "cutting-wall", floor.OsmKey, floor.BaseHeight,
                        SurfaceHeights.Ground + ObstacleRules.CuttingWallHeight);
                    var run = new List<MapPoint>();
                    var runs = new List<List<MapPoint>>();
                    for (int i = 0; i < ring.Count; i++)
                    {
                        MapPoint a = ring[i];
                        MapPoint b = ring[(i + 1) % ring.Count];
                        double length = LineBuffer.Distance(a, b);
                        int n = Math.Max(1, (int)Math.Ceiling(length / ObstacleRules.CuttingWallSampleStep));
                        for (int k = 0; k < n; k++)
                        {
                            MapPoint p0 = Lerp(a, b, (double)k / n);
                            MapPoint p1 = Lerp(a, b, (double)(k + 1) / n);
                            MapPoint mid = Lerp(a, b, (k + 0.5) / n);
                            if (OnSectionBorder(mid) || CoveredByDeck(decks, mid) || OnMaskSeam(mid, a, b))
                            {
                                if (run.Count > 0) { runs.Add(run); run = new List<MapPoint>(); }
                                continue;
                            }
                            if (run.Count == 0) { run.Add(p0); }
                            run.Add(p1);
                        }
                    }
                    if (run.Count > 0) { runs.Add(run); }
                    foreach (List<MapPoint> part in runs)
                    {
                        AddBuffered(part, ObstacleRules.CuttingWallThickness, spec);
                    }
                }
            }

            /// <summary>A sample on a seam between two included mask rectangles (made by the clip, inside the area); the real mask border keeps its wall.</summary>
            private bool OnMaskSeam(MapPoint mid, MapPoint a, MapPoint b)
            {
                if (grid.Mask == null) { return false; }
                // Tested at the sample midpoint (a tiny segment along the edge), so a sample that straddles the point where the
                // border turns into a seam is decided by its middle and leaves no gap.
                double length = LineBuffer.Distance(a, b);
                if (length <= 0) { return false; }
                double h = 5e-4 / length;
                MapPoint s0 = new MapPoint(mid.X - (b.X - a.X) * h, mid.Y - (b.Y - a.Y) * h);
                MapPoint s1 = new MapPoint(mid.X + (b.X - a.X) * h, mid.Y + (b.Y - a.Y) * h);
                return grid.Mask.IsOnMaskCut(s0, s1) && !grid.Mask.IsBorderSegment(s0, s1);
            }

            private static MapPoint Lerp(MapPoint a, MapPoint b, double t)
            {
                return new MapPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
            }

            private bool OnSectionBorder(MapPoint p)
            {
                const double eps = 1e-6;
                return Math.Abs(p.X - section.MinX) < eps || Math.Abs(p.X - section.MaxX) < eps
                    || Math.Abs(p.Y - section.MinY) < eps || Math.Abs(p.Y - section.MaxY) < eps;
            }

            private static bool CoveredByDeck(List<SurfacePiece> decks, MapPoint p)
            {
                foreach (SurfacePiece deck in decks)
                {
                    if (deck.Bounds.Contains(p) && PolygonClip.PointInPolygon(p, deck.Polygon.Outer)) { return true; }
                }
                return false;
            }

            /// <summary>
            /// The border barrier ("mask-barrier", class Barrier, key "mask-border"): a low collider box
            /// <see cref="ObstacleRules.MaskBarrierThickness"/> thick and <see cref="ObstacleRules.MaskBarrierHeight"/> high on the included side
            /// of every border edge of the area mask. One piece per 50 m cell edge, so the bounds centre falls into the included chunk.
            /// At a concave corner (both cells ahead of the edge end are included) the piece is extended by the thickness along the
            /// edge, which closes the corner square on included ground; at a convex corner the neighbouring pieces overlap in the corner square.
            /// Pieces are clipped to the section.
            /// </summary>
            private void BuildMaskBarrier()
            {
                const double probe = 1.0;
                double t = ObstacleRules.MaskBarrierThickness;
                AreaMask mask = grid.Mask;
                foreach (MaskEdge e in mask.BorderEdges(false))
                {
                    double len = LineBuffer.Distance(e.A, e.B);
                    if (len <= ObstacleRules.GeometryEpsilon) { continue; }
                    double dx = (e.B.X - e.A.X) / len, dy = (e.B.Y - e.A.Y) / len;
                    double nx = -dy, ny = dx;   // left normal: the included side
                    bool extendEnd = mask.IsIncludedAt(e.B.X + dx * probe + nx * probe, e.B.Y + dy * probe + ny * probe)
                        && mask.IsIncludedAt(e.B.X + dx * probe - nx * probe, e.B.Y + dy * probe - ny * probe);
                    bool extendStart = mask.IsIncludedAt(e.A.X - dx * probe + nx * probe, e.A.Y - dy * probe + ny * probe)
                        && mask.IsIncludedAt(e.A.X - dx * probe - nx * probe, e.A.Y - dy * probe - ny * probe);
                    double sx = extendStart ? t : 0.0, ex = extendEnd ? t : 0.0;
                    var a = new MapPoint(e.A.X - dx * sx, e.A.Y - dy * sx);
                    var b = new MapPoint(e.B.X + dx * ex, e.B.Y + dy * ex);
                    var ring = new List<MapPoint>
                    {
                        a, b, new MapPoint(b.X + nx * t, b.Y + ny * t), new MapPoint(a.X + nx * t, a.Y + ny * t),
                    };
                    List<MapPoint> clipped = PolygonClip.ClipToRect(ring, section);
                    List<MapPoint> cleaned = clipped.Count >= 3 ? Triangulator.CleanRing(clipped, true) : null;
                    if (cleaned == null) { continue; }
                    var poly = new MapPolygon(cleaned);
                    TriangleMesh mesh = Triangulator.Triangulate(poly);
                    if (!mesh.Success)
                    {
                        result.DroppedPolygons++;
                        result.Problems.Add("mask-border (mask-barrier): dropped, " + mesh.Problem);
                        continue;
                    }
                    var piece = new ObstaclePiece
                    {
                        Class = CityClass.Barrier,
                        Kind = "mask-barrier",
                        OsmKey = "mask-border",
                        BaseHeight = 0.0,
                        TopHeight = ObstacleRules.MaskBarrierHeight,
                        HasCollider = true,
                        Polygon = poly,
                        Mesh = mesh,
                        Bounds = PolygonClip.Bounds(poly.Outer),
                    };
                    grid.ChunkOf(piece.Bounds.CenterX, piece.Bounds.CenterY, out int row, out int col);
                    piece.Row = row;
                    piece.Col = col;
                    // All four sides, also on the section border: the box stays closed.
                    for (int i = 0; i < cleaned.Count; i++)
                    {
                        MapPoint p0 = cleaned[i], p1 = cleaned[(i + 1) % cleaned.Count];
                        if (LineBuffer.Distance(p0, p1) > ObstacleRules.GeometryEpsilon)
                        {
                            piece.SideWalls.Add(new SideWall(p0, p1, 0.0, ObstacleRules.MaskBarrierHeight));
                        }
                    }
                    result.Pieces.Add(piece);
                }
            }

            private void BuildRailings(SurfaceResult surfaces)
            {
                foreach (RailingLine railing in surfaces.Railings)
                {
                    AddBuffered(railing.Points, ObstacleRules.RailingThickness,
                        Make(CityClass.Barrier, "bridge-railing", railing.OsmKey, railing.DeckHeight,
                            railing.DeckHeight + SurfaceHeights.RailingHeight));
                }
            }
        }
    }
}
