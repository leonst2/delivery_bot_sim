/* First section (rectangle from section.geojson, ~620 x 290 m). Data © OpenStreetMap contributors, ODbL. */

[out:json][timeout:180];

// The area drawn in geojson.io (lat lon pairs)
nwr(48.35765152070968,10.89730455771246,48.360250266915216,10.905677519162737)->.area;

(
  // Streets, footways, cycleways, steps, service roads, pedestrian areas
  way.area["highway"];
  // Crossings, kerbs, traffic signals and other point features on the street network
  node.area["highway"];
  node.area["crossing"];
  // Street and sidewalk surfaces mapped as areas (area:highway), squares
  nwr.area["area:highway"];
  nwr.area["place"="square"];
  // Tram and rail tracks (Augsburg trams run in the streets)
  way.area["railway"];
  // Buildings (and parts, for heights)
  nwr.area["building"];
  nwr.area["building:part"];
  // Water: rivers, canals (Lechkanäle), ponds, fountains
  nwr.area["waterway"];
  nwr.area["natural"];
  nwr.area["amenity"="fountain"];
  // Green areas and land use (meadows, parks, gardens, pitches, playgrounds, parking)
  nwr.area["landuse"];
  nwr.area["leisure"];
  nwr.area["amenity"="parking"];
  // Bridges and tunnels that aren't tagged on a highway (man_made=bridge outlines)
  nwr.area["man_made"];
  // Static obstacles: walls, fences, bollards, kerbs, benches, poles, street furniture
  nwr.area["barrier"];
  node.area["amenity"~"^(bench|waste_basket|bicycle_parking|post_box|vending_machine)$"];
  node.area["power"="pole"];
);
// Full geometry: ways with their nodes, relations (multipolygons) with their members
out body;
>;
out skel qt;
