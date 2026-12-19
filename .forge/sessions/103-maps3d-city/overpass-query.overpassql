/*
  Epic #103 sample: everything the city importer needs inside the area drawn in geojson.io
  ("Augsburg - Bavaria, Germany", about 2.2 x 2.0 km, 2.65 km²).
  Run on https://overpass-turbo.eu, then Export > Data > GeoJSON (download).
  Data © OpenStreetMap contributors, ODbL.
*/
[out:json][timeout:180];

// The area drawn in geojson.io (lat lon pairs)
nwr(poly:"48.355599 10.9010945 48.3544699 10.9018573 48.3533408 10.9071281 48.3583784 10.9116012 48.363931 10.9106996 48.3650538 10.9142968 48.36639 10.912355 48.3679998 10.911143 48.3708828 10.9097535 48.3706847 10.907135 48.3710718 10.8987322 48.3701274 10.8915891 48.3672943 10.8848616 48.363424 10.8886066 48.3597444 10.8921146 48.3569124 10.896968")->.area;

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
