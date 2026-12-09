// Map data format (PRD Section 10.8). Everything map-specific is data in /maps,
// loaded by the same rules code. Coordinates: x is east, z is south, y is up, in meters.

/** A straight wall segment between two points on the floor. Must be axis-aligned. */
export type WallSegment = [x1: number, z1: number, x2: number, z2: number];

export interface DoorDef {
  id: string;
  /** Center of the doorway. */
  x: number;
  z: number;
  /** Width of the door panel. */
  width: number;
  /** The direction the closed door spans: along x (in a wall running east-west) or along z. */
  axis: "x" | "z";
}

/** One rectangle of a room. A room that is not a rectangle is several of these with the same name. */
export interface RoomDef {
  name: string;
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  /** Open to the sky: no ceiling (the Garden Courtyard). */
  outdoor?: boolean;
  /**
   * A walled-off part of the room (a back office, a study), joined to the rest by an inner door.
   * Walls go between parts, but for every rule (tasks, hiding spots, doors) it is the same room
   * (GDD 26.15).
   */
  part?: string;
}

/**
 * A solid piece of furniture (bed, table, shelf, counter...). Each is its own object with an id,
 * so hands-on interactions can attach to it later (GDD 26.5). It blocks walking; low furniture
 * does not block sight.
 */
export interface FurnitureDef {
  id: string;
  /** What it is, for drawing: "bed", "table", "shelf"... */
  kind: string;
  room: string;
  /** Center of the box on the floor. */
  x: number;
  z: number;
  sizeX: number;
  sizeZ: number;
  heightM: number;
  /** The station this piece is the body of (a clock case, the bell's pedestal): you use that
   * station by standing next to the piece, so its point may sit inside it. */
  of?: string;
}

/** A wardrobe, cupboard or curtain a player can hide in (GDD Section 6). It is also solid furniture. */
export interface HidingSpotDef {
  id: string;
  kind: "wardrobe" | "cupboard" | "curtain";
  /** Center of the furniture; a hidden player sits here. */
  x: number;
  z: number;
  sizeX: number;
  sizeZ: number;
  /** Where a player stands when they step out. */
  exit: { x: number; z: number };
}

/** The task minigames that exist. Each map's task list picks from these (GDD Section 9). */
export type TaskMinigame =
  | "candelabra"
  | "stove"
  | "clock"
  | "letter"
  | "cradle"
  | "piano"
  | "boiler"
  | "switchboard"
  | "mirror"
  | "trunk"
  | "sheets"
  | "roses"
  | "shutters"
  | "portraits"
  // The new tasks (GDD 26.18, step 7): E1 restore the power, E4 open the safe, N7 the guest who isn't there.
  | "fuses"
  | "safe"
  | "guest";

/** The minigames for taking a relic, one per kind of hiding place (GDD Section 10). */
export type RelicMinigame = "lockbox" | "dig" | "drain";

export type MinigameKind = TaskMinigame | RelicMinigame;

/** Where a fetched item may lie: on the floor, or on something heightM high. */
export interface ItemPlace {
  x: number;
  z: number;
  heightM: number;
}

/** A place in the map where a task is done. */
export interface TaskStationDef {
  id: string;
  name: string;
  room: string;
  minigame: TaskMinigame;
  x: number;
  z: number;
  /** Visible tasks leave a change everyone can see (GDD 9), which the possessed cannot fake. */
  visible: boolean;
  /** Noisy tasks make a sound the ghost can hear when done badly (GDD 9). */
  noisy: boolean;
  /**
   * Where the task's clue lies (the clock's guest book, GDD 26.5), and how high: on a table,
   * or with stand set, on its own stand.
   */
  clue?: { x: number; z: number; heightM: number; stand?: boolean };
  /**
   * The new version of this task, being tried (GDD 26.18): played only in a room made for trying
   * tasks, until the owner approves it. What it needs fetched, if anything, lies at one of the places each night.
   */
  /** count: how many of the item the task needs at most (default 1), brought one at a time; each is set down at the task
   * when it is opened. countMin: the fewest it needs (default count); each player's task rolls how many, from countMin to count. */
  trial?: {
    /** usedUp: the item stays at the task, set down there when it is first opened (the fuse goes into its panel). */
    errand?: { item: import("./protocol.ts").ItemKind; missing: string; places: ItemPlace[]; count?: number; countMin?: number; usedUp?: boolean };
    /** A new task that no night deals yet, not even a test night's: it is only given to try it (GDD 26.18). */
    only?: boolean;
    /** The safe (E4): where the cards with its code may lie, each in its room; each night picks one in each of a few rooms. */
    cards?: (ItemPlace & { room: string })[];
    /** The guest who isn't there (N7): where the guest may stand in the room. */
    spots?: { x: number; z: number }[];
  };
}

/**
 * Someone who died in the hotel: tonight's ghost may be them (the mystery pilot, GDD 26.13).
 * Each clue task shows one of these pictures, picked by the task's minigame.
 */
export interface SuspectDef {
  id: string;
  /** "the Bride" */
  name: string;
  /** Their belonging, one of the map's relic names: the right offering on the altar. */
  belonging: string;
  /** Their sign on a clue's picture, until the Phase 8 art: one emoji. */
  icon: string;
  /** What each clue task shows when it points at them, by minigame: "a face in a veil". */
  clues: Partial<Record<TaskMinigame, string>>;
}

/** One place to search in a relic hiding spot: a pot, a patch of soil, a drawer. */
export interface SearchPlaceDef {
  id: string;
  x: number;
  z: number;
}

/**
 * A place a relic can be hidden, and how it is taken out (GDD Section 10). A spot with
 * `places` is a group of places to search (GDD 26.5): the relic is in one of them, and the
 * others are empty. A spot without them is one place at x, z.
 */
export interface RelicSpotDef {
  id: string;
  /** What the player sees: "Search the planter". */
  label: string;
  room: string;
  minigame: RelicMinigame;
  /** The spot's place, or its first place when it has several. */
  x: number;
  z: number;
  places?: SearchPlaceDef[];
}

/** Every place to search in a spot: its own places, or the spot itself. */
export function searchPlaces(spot: RelicSpotDef): SearchPlaceDef[] {
  return spot.places ?? [{ id: spot.id, x: spot.x, z: spot.z }];
}

/**
 * One floor of the map (GDD 21.1: every map has 3). The simulation is flat, so each floor's
 * rooms are laid out in their own area of the plane, side by side with the other floors.
 * The game draws each floor at its real place: simulation x, z plus the shift, at height y.
 */
export interface LevelDef {
  id: string;
  name: string;
  /** This floor's area in the simulation plane. Floors must not overlap. */
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  /** Height of the floor surface, in meters (the ground floor is 0, the basement below 0). */
  y: number;
  /** Added to simulation x and z to get where this floor really is. */
  shiftX: number;
  shiftZ: number;
}

/**
 * A straight flight of stairs between two floors. Walking up past the middle step moves you
 * from the lower floor's area of the plane to the upper floor's; on screen it is one flight.
 * The stairwell's side walls and end walls come from this definition, so leave the stairwell
 * itself free of map walls.
 */
export interface StairDef {
  id: string;
  lower: string;
  upper: string;
  /** Middle of the bottom step, in the lower floor's simulation coordinates. */
  x: number;
  z: number;
  /** The way you face walking up. */
  dir: "+x" | "-x" | "+z" | "-z";
  lengthM: number;
  widthM: number;
}

/**
 * The Bellboy (Marrow Hotel): every ringEverySec it rings a service bell in the room it is in,
 * and while wandering it now and then swings open a closed door within swingRangeM.
 */
export interface BellboyTrickDef {
  kind: "bellboy";
  /** Seconds between rings, picked at random in [min, max]. */
  ringEverySec: [number, number];
  /** Seconds between door swings, picked at random in [min, max]. */
  swingEverySec: [number, number];
  swingRangeM: number;
}

export type GhostTrickDef = BellboyTrickDef;

export interface MapData {
  id: string;
  name: string;
  wallHeightM: number;
  wallThicknessM: number;
  levels: LevelDef[];
  stairs: StairDef[];
  walls: WallSegment[];
  doors: DoorDef[];
  rooms: RoomDef[];
  hidingSpots: HidingSpotDef[];
  /** Salt jar spots, one per possible player (GDD 8.3 / 21.1). Each refills 1 handful once. */
  saltJars: { id: string; x: number; z: number }[];
  /** Task stations, in different areas, never in the basement (GDD Section 9). */
  tasks: TaskStationDef[];
  /** Places a relic can be hidden, never in the Main Hall or the basement (GDD Section 10). */
  relicSpots: RelicSpotDef[];
  /** This map's relic names, used in order for the relics of a match. */
  relicNames: string[];
  /** Who the ghost may have been (GDD 26.13). Without them, the map has no mystery. */
  suspects?: SuspectDef[];
  spawns: { x: number; z: number }[];
  /** Solid furniture that is not a hiding spot. */
  furniture: FurnitureDef[];
  /** The meeting bell (GDD 16), in the Main Hall. */
  bell?: { x: number; z: number };
  /** The fuse box (GDD 14). */
  fuseBox?: { x: number; z: number };
  /** The door with one slot per relic that locks the Ritual Room's area (GDD 10). One of `doors`. */
  relicDoor?: string;
  /** Where the ghost sleeps at the start of the night: far from the spawn, outside the locked area. */
  ghostStart?: { x: number; z: number };
  /** Center of the ritual altar and its circle (GDD 11). */
  altar?: { x: number; z: number };
  /** This map's ghost trick and its numbers (GDD 12.5). Rules code never names a map. */
  ghostTrick?: GhostTrickDef;
  /**
   * Each room's colour by room name, as "#rrggbb", so rooms look different in the grey box
   * (GDD 26.10). Its floor, ceiling and walls are drawn in it until the Phase 8 art.
   */
  roomColors?: Record<string, string>;
}

export const HIDING_SPOT_HEIGHT_M = 2;

export function hidingSpotBox(spot: HidingSpotDef): FloorBox {
  return { x: spot.x, z: spot.z, sizeX: spot.sizeX, sizeZ: spot.sizeZ };
}

export function furnitureBox(f: FurnitureDef): FloorBox {
  return { x: f.x, z: f.z, sizeX: f.sizeX, sizeZ: f.sizeZ };
}

/** An axis-aligned box on the floor: center and full size. */
export interface FloorBox {
  x: number;
  z: number;
  sizeX: number;
  sizeZ: number;
}

/** Turns a wall segment into a solid box with the map's wall thickness. */
export function wallBox(segment: WallSegment, thickness: number): FloorBox {
  const [x1, z1, x2, z2] = segment;
  if (x1 !== x2 && z1 !== z2) throw new Error(`Wall segment ${segment.join(",")} is not axis-aligned`);
  const alongX = z1 === z2;
  return {
    x: (x1 + x2) / 2,
    z: (z1 + z2) / 2,
    // Extend by half the thickness at each end so corners close without gaps.
    sizeX: alongX ? Math.abs(x2 - x1) + thickness : thickness,
    sizeZ: alongX ? thickness : Math.abs(z2 - z1) + thickness,
  };
}

/** The closed door panel as a solid box. */
export function doorBox(door: DoorDef, thickness: number): FloorBox {
  return {
    x: door.x,
    z: door.z,
    sizeX: door.axis === "x" ? door.width : thickness,
    sizeZ: door.axis === "x" ? thickness : door.width,
  };
}

export function roomAt(map: MapData, x: number, z: number): RoomDef | undefined {
  return map.rooms.find((r) => x >= r.minX && x <= r.maxX && z >= r.minZ && z <= r.maxZ);
}

/** The room rectangle at a place, or the nearest one (for a place in a doorway or on the stairs). */
export function nearestRoom(map: MapData, x: number, z: number): RoomDef {
  let best = map.rooms[0]!;
  let bestDist = Infinity;
  for (const r of map.rooms) {
    const dx = Math.max(r.minX - x, 0, x - r.maxX);
    const dz = Math.max(r.minZ - z, 0, z - r.maxZ);
    const d = Math.hypot(dx, dz);
    if (d < bestDist) {
      best = r;
      bestDist = d;
    }
  }
  return best;
}

/** One room's side of a wall: where its colour is drawn. */
export interface WallFace {
  room: string;
  /** Middle of the face on the wall's center line. */
  x: number;
  z: number;
  /** Length along the wall. */
  length: number;
  /** The wall runs along x (an east-west wall) or along z. */
  axis: "x" | "z";
  /** Which way the face looks, into its room: +1 or -1 along the other axis. */
  facing: 1 | -1;
}

const FACE_EPS = 1e-3;

/** Every room's side of every wall, so each room's walls can be drawn in its own colour. */
export function wallFaces(map: MapData): WallFace[] {
  const faces: WallFace[] = [];
  for (const [x1, z1, x2, z2] of map.walls) {
    const alongX = z1 === z2;
    const at = alongX ? z1 : x1;
    const from = Math.min(alongX ? x1 : z1, alongX ? x2 : z2);
    const to = Math.max(alongX ? x1 : z1, alongX ? x2 : z2);
    for (const r of map.rooms) {
      const [lo, hi] = alongX ? [r.minX, r.maxX] : [r.minZ, r.maxZ];
      const start = Math.max(from, lo);
      const end = Math.min(to, hi);
      if (end - start < FACE_EPS) continue;
      // The wall is this room's edge when it lies on one of the room's two sides across it.
      const [near, far] = alongX ? [r.minZ, r.maxZ] : [r.minX, r.maxX];
      const facing = Math.abs(at - near) < FACE_EPS ? 1 : Math.abs(at - far) < FACE_EPS ? -1 : 0;
      if (facing === 0) continue;
      const mid = (start + end) / 2;
      faces.push({ room: r.name, x: alongX ? mid : at, z: alongX ? at : mid, length: end - start, axis: alongX ? "x" : "z", facing });
    }
  }
  return faces;
}
