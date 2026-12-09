// The HUD states the parity check compares (task P2-02). Each is the mockup's `#solo&demo=p2,<mockup>` and the game's
// -uicapture shot `s6-<name>`; AppFlow.UiCapture.cs sets the game up the same way for each name. Add a state to both.
export const STATES = [
  { name: 'hud', mockup: '' },
  { name: 'float', mockup: 'float' },
  { name: 'menu', mockup: 'menu' },
  { name: 'layers', mockup: 'layers' },
  { name: 'slope', mockup: 'slope' },
  { name: 'exposure', mockup: 'aspect' },
  { name: 'depth', mockup: 'depth' },
  { name: 'contours', mockup: 'contours' },
  { name: 'slope-contours', mockup: 'layers,slope,contours' },
  { name: 'tray-lifts', mockup: 'tray' },
  { name: 'tray-trails', mockup: 'ttrails' },
  { name: 'tray-snow', mockup: 'snow' },
  { name: 'tray-infra', mockup: 'infra' },
  // Task P3-06: a tool armed, its window at step 1.
  { name: 'tool-lift', mockup: 'liftorigin' },
  { name: 'tool-trail', mockup: 'trailpaint' },
  { name: 'tool-lift-review', mockup: 'liftreview' },
  { name: 'tool-trail-review', mockup: 'trailreview' },
  // Task P3-08: Edit trail and Remove trail on a built trail (TF-07), and Analysis › Trails; p3 draws the mockup without
  // its Phase 2 switch, as these are live from task 08.
  { name: 'tool-trail-edit', mockup: 'trailfix', p3: true },
  { name: 'tool-trail-remove', mockup: 'trailgone', p3: true },
  { name: 'analysis-trails', mockup: 'atrails', p3: true },
  // Task P3-10 part 2: trails made of sections (owner NT24–NT41): the trail's pane, Edit sections' clicks and their
  // hovers, Cut, and New trail's Continues. The game's states come with PR B2.
  { name: 'tool-trail-sections', mockup: 'trailsecs', p3: true },
  { name: 'tool-sections-route', mockup: 'trailroute', p3: true },
  { name: 'tool-sections-merge', mockup: 'trailmerge', p3: true },
  { name: 'tool-sections-takeout', mockup: 'trailtakeout', p3: true },
  { name: 'tool-sections-middle', mockup: 'trailmiddle', p3: true },
  { name: 'tool-sections-near', mockup: 'trailnear', p3: true },
  { name: 'tool-sections-nearjoin', mockup: 'trailnearjoin', p3: true },
  { name: 'tool-sections-cut', mockup: 'trailcut', p3: true },
  { name: 'tool-sections-cutbend', mockup: 'trailcutbend', p3: true },
  { name: 'tool-sections-junction', mockup: 'trailjunction', p3: true },
  { name: 'tool-sections-reroute', mockup: 'trailreroute', p3: true },
  { name: 'tool-sections-rerouted', mockup: 'trailrerouted', p3: true },
  { name: 'tool-sections-esc', mockup: 'trailsecsundo', p3: true },
  { name: 'tool-trail-continue', mockup: 'trailcontinue', p3: true },
  // Task P3-15: the Terrain tab's four brushes mid-stroke, and the close ask (BR18).
  { name: 'tray-terrain', mockup: 'terrainraise', p3: true },
  { name: 'tool-terrain-flatten', mockup: 'terrainflatten', p3: true },
  { name: 'tool-terrain-smooth', mockup: 'terrainsmooth', p3: true },
  { name: 'tool-terrain-slope', mockup: 'terrainslope', p3: true },
  { name: 'tool-terrain-ask', mockup: 'terrainask', p3: true },
  { name: 'analysis', mockup: 'aoverview' },
  { name: 'analysis-lifts', mockup: 'alifts' },
  { name: 'analysis-weather', mockup: 'aweather' },
  { name: 'analysis-finances', mockup: 'afinances' },
  // Task 4.25 PR B: Analysis › Grooming, its Equipment, the buy card and the empty fleet.
  { name: 'analysis-grooming', mockup: 'groom,agrooming' },
  { name: 'grooming-equipment', mockup: 'groom,groomfleet' },
  { name: 'grooming-buy', mockup: 'groom,groombuy' },
  { name: 'grooming-none', mockup: 'groom,groomnone' },
  // Task 4.37: the grooming overhaul: Groom or Push, the three push levels, the next 24 hours.
  { name: 'grooming-24h', mockup: 'groom24' },
  { name: 'grooming-24h-needs', mockup: 'groom24needs' },
  { name: 'grooming-push-levels', mockup: 'groom24levels' },
  { name: 'grooming-push-thin', mockup: 'groom24thin' },
  { name: 'grooming-push-card', mockup: 'groom24cardlevels', p3: true },
  { name: 'grooming-in-push-card', mockup: 'groom24push', p3: true },
  { name: 'grooming-push-stuck', mockup: 'groom24stuck' },
  // Task 4.16 commit 4: Analysis › Snowmaking: Trails, Water and pumps, Problems, and no network yet.
  { name: 'analysis-snowmaking', mockup: 'sntab' },
  { name: 'snowmaking-water', mockup: 'sntabsupply' },
  { name: 'snowmaking-problems', mockup: 'sntabissues' },
  { name: 'snowmaking-none', mockup: 'sntabbare' },
  { name: 'rstats', mockup: 'rstats' },
  // Task P2-06: a background download in the bar, running, waiting and stopped.
  { name: 'dl', mockup: 'dl' },
  { name: 'dlwait', mockup: 'dlwait' },
  { name: 'dlfail', mockup: 'dlfail' },
];

// Parts whose words are live in the game (the resort's name, the time, the elevation) or placeholders in the mockup:
// their box, colours and type are compared, not their text.
export const NO_TEXT = new Set([
  'bar-resort-name', 'bar-day', 'bar-date', 'bar-clock', 'bar-elev-value', 'bar-readout', 'menu-head', 'rstats-head',
  'analysis-head', 'legend-head', 'rstats-foot',
]);

export const TOLERANCE = { px: 2, colour: 6, fontSize: 0.5 };
