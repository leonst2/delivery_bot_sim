- T1 done: tram body, roof, bed and rail pattern generators in SurfacePatterns
- T5 done: pure TramVisualLayout (boxes, slots, UV rules) with 12 tests
- T2 done: SurfacePatternsTests cover the four tram generators (CitySurfaces suite 105 green)
- T3 done: catalog gets TramBody/TramRoof/TramBed/Rail kinds, TramBody/TramRoof/TramDark entries (CitySurfaces suite 106 green)
- T4 done: Build Surfaces generates the tram textures (explicit cases, unknown kind throws); not run (lead T9)
- T6 done: TramMaterialSet and serialized tramBody/tramRoof/tramDark fields on TramNetworkAsset
- T7 done: TramAgent builds one shared procedural mesh per module kind (head/tail/pantograph/middle, owned by the spawner's TramVisuals, destroyed on Begin/OnDestroy); spawner reads TramNetworkAsset.Materials with a once-logged Shader.Find fallback
- T8 done: importer links tramBody/tramRoof/tramDark on TramNetworkAsset; full EditMode suite 1033/1033 green
- T9 done: Build Surfaces wrote the TramBody/TramRoof/TramBed/Rail textures and the TramBody/TramRoof/TramDark materials and updated TramBed/Rail; the first run left the legacy texture slots empty (textures not yet imported), the second filled them, a third run gives no diff.
- T10 done: Augsburg re-imported: AugsburgCity.prefab gains the tramBody/tramRoof/tramDark references and the 21 Chunk_*_TramBed meshes get the 3 m texture tile (Rail_Visual unchanged, already 1 m); a second import gives no diff; EditMode 1033/1033.
- T7 review fix: explicit tangents, body v inset, module size consts unified, fallback materials destroyed by mode
- T5 review fix: test pins ColliderLength to TramPlacement.ModuleLength (TramAgent width/height now read the layout)
- T11 done: README (surfaces, Trams, tram railway) and one CLAUDE.md line

## Manual checks

- [ ] CitySim Play, trams on: light body, blue stripe, dark window band; side lighting plausible from every angle (normal maps with tangents), no pink/flat material, no z-fighting at the joints.
- [ ] Roof units, one pantograph (middle module), bogie skirts and gangway bellows visible; no dark edge along the roof line at a distance; judge the window band height (1.6–2.55 m).
- [ ] Minimap boxes, braking before the robot and the crash stop unchanged.
- [ ] Scene view along a track: bed texture with the 3 m joint grid, no stretching; rails read as steel.
- [ ] Optional: standalone build shows a textured tram (no Shader.Find fallback warning).
