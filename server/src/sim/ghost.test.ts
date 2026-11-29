import { beforeAll, describe, expect, it } from "vitest";
import {
  config,
  ghostOnSalt,
  initPhysics,
  saltLineInFront,
  type SaltLineDef,
  initialMoveState,
  nightPart,
  PhysicsWorld,
  SIM_DT,
  stepMovement,
  summonSpots,
  worldDistance,
  type MapData,
  type MoveInput,
  type NightPart,
} from "@haunted/shared";
import { marrowHotelGreybox, oneFloorTestMap as map } from "@haunted/maps";
import { Ghost, type GhostTarget, type GhostWorld } from "./ghost.ts";
import { NavMap } from "./navmap.ts";

let nav: NavMap;
let physics: PhysicsWorld;

beforeAll(async () => {
  await initPhysics();
  nav = await NavMap.create(map);
  physics = new PhysicsWorld(map);
});

function player(over: Partial<GhostTarget> & { id: string; x: number; z: number }): GhostTarget {
  return { health: "alive", hidingSpot: null, flashlightOn: true, noiseM: 0, immune: false, ...over };
}

/** A test world: fixed players, real walls for line of sight, doors that start closed. */
function makeWorld(players: GhostTarget[], m: MapData = map, walls: PhysicsWorld = physics) {
  const open = new Set<string>();
  const log = {
    hits: [] as string[],
    events: [] as string[],
    noises: [] as { x: number; z: number; radiusM: number }[],
    salt: [] as SaltLineDef[],
    /** Set to the altar to have the ritual running. */
    ritual: null as { x: number; z: number } | null,
    /** Set above 1 for a blackout. */
    speed: 1,
  };
  const world: GhostWorld = {
    players: () => players,
    lineOfSight: (a, b, h) => walls.lineOfSight(a, b, h),
    distance: (a, b) => worldDistance(m, a, b),
    doors: m.doors,
    isDoorOpen: (id) => open.has(id),
    openDoor: (id) => open.add(id),
    hidingSpots: m.hidingSpots,
    takeNoises: () => log.noises.splice(0),
    hit: (id) => {
      log.hits.push(id);
      const p = players.find((q) => q.id === id);
      if (p) p.health = "downed";
    },
    huntEvent: (phase) => log.events.push(phase),
    ritualAt: () => log.ritual,
    takeSaltAt: (x, z) => {
      const i = log.salt.findIndex((line) => ghostOnSalt(x, z, line));
      if (i < 0) return false;
      log.salt.splice(i, 1);
      return true;
    },
    speedMult: () => log.speed,
  };
  return { world, log, open };
}

function run(ghost: Ghost, seconds: number, part: NightPart, each?: () => void) {
  for (let t = 0; t < seconds; t += SIM_DT) {
    ghost.update(SIM_DT, part, 4);
    each?.();
  }
}

describe("night clock (GDD 4.2)", () => {
  it("splits a 12 minute night into quiet, calm, restless, furious and dawn", () => {
    const len = 12 * 60;
    expect(nightPart(30, len)).toBe("quiet");
    expect(nightPart(61, len)).toBe("calm");
    expect(nightPart(4 * 60 + 1, len)).toBe("restless");
    expect(nightPart(8 * 60 + 1, len)).toBe("furious");
    expect(nightPart(len, len)).toBe("dawn");
  });
});

describe("ghost", () => {
  it("sleeps during the quiet part", () => {
    const { world } = makeWorld([player({ id: "a", x: 0, z: 6, noiseM: 16 })]);
    const ghost = new Ghost(nav, world, { x: 0, z: 10 });
    run(ghost, 5, "quiet");
    expect(ghost.state).toBe("asleep");
    expect(Math.hypot(ghost.x - 0, ghost.z - 10)).toBeLessThan(0.5);
  });

  it("hears a running player and goes to investigate", () => {
    const p = player({ id: "a", x: 5, z: 8, noiseM: config.ghost.hearingM.run });
    const { world } = makeWorld([p]);
    const ghost = new Ghost(nav, world, { x: -5, z: 4 });
    run(ghost, 0.1, "calm");
    expect(ghost.state).toBe("investigate");
    const start = Math.hypot(ghost.x - p.x, ghost.z - p.z);
    run(ghost, 2, "calm");
    expect(Math.hypot(ghost.x - p.x, ghost.z - p.z)).toBeLessThan(start - 1.5);
  });

  it("does not hear a crouching player outside 3 m", () => {
    const { world } = makeWorld([player({ id: "a", x: 5, z: 8, noiseM: config.ghost.hearingM.crouch, flashlightOn: false })]);
    const ghost = new Ghost(nav, world, { x: -5, z: 4 });
    ghost.yaw = Math.PI; // facing away (south)
    run(ghost, 0.1, "calm");
    expect(ghost.state).toBe("wander");
  });

  it("cannot see a silent player through a wall", () => {
    // Ghost in the Main Hall facing north, player in the Kitchen behind the wall, flashlight on.
    const { world } = makeWorld([player({ id: "a", x: 5, z: -8, flashlightOn: true })]);
    const ghost = new Ghost(nav, world, { x: 5, z: 2 });
    ghost.yaw = 0;
    run(ghost, 0.05, "calm");
    expect(ghost.state).toBe("wander");
  });

  it("sees a silent player in front of it with a flashlight on", () => {
    const { world } = makeWorld([player({ id: "a", x: 0, z: 2, flashlightOn: true })]);
    const ghost = new Ghost(nav, world, { x: 0, z: 10 });
    ghost.yaw = 0; // facing north, toward the player
    run(ghost, 0.05, "calm");
    expect(ghost.state).toBe("investigate");
  });

  it("warns 2 s before a hunt, then hunts and catches a player standing in the open", () => {
    // Loud enough to be heard anywhere on the map, so the test does not depend on where the ghost wandered.
    const victim = player({ id: "a", x: 3, z: 6, flashlightOn: true, noiseM: 100 });
    const { world, log } = makeWorld([victim]);
    const ghost = new Ghost(nav, world, { x: -5, z: 9 });
    const between = config.ghost.parts.calm.betweenHuntsSec * config.ghost.playerCountIntervalMult[4];
    run(ghost, between - 0.5, "calm");
    expect(log.events).toEqual([]);
    run(ghost, 1, "calm");
    expect(log.events).toEqual(["warning"]);
    run(ghost, config.ghost.preHuntSilenceSec, "calm");
    expect(log.events).toContain("start");
    for (let t = 0; t < 15 && log.hits.length === 0; t += SIM_DT) ghost.update(SIM_DT, "calm", 4);
    expect(log.hits).toEqual(["a"]);
    expect(log.events.at(-1)).toBe("end");
    expect(ghost.state).toBe("retreat");
  });

  it("does not find a silent hidden player it never saw", () => {
    const hidden = player({ id: "a", x: 7.6, z: 10, hidingSpot: "hall-wardrobe-east", flashlightOn: false });
    const { world, log } = makeWorld([hidden]);
    const ghost = new Ghost(nav, world, { x: -5, z: 4 });
    run(ghost, 0.05, "calm");
    (ghost as unknown as { startHunt(s: number): void }).startHunt(config.ghost.parts.calm.huntSec);
    run(ghost, config.ghost.parts.calm.huntSec + 1, "calm");
    expect(log.hits).toEqual([]);
  });

  it("checks the hiding spot next to where it lost a player, and finds them there", () => {
    const p = player({ id: "a", x: 6.7, z: 10, flashlightOn: true, noiseM: config.ghost.hearingM.walk });
    const { world, log } = makeWorld([p]);
    const ghost = new Ghost(nav, world, { x: 0, z: 9 });
    run(ghost, 0.05, "calm");
    (ghost as unknown as { startHunt(s: number): void }).startHunt(config.ghost.parts.calm.huntSec);
    run(ghost, 0.2, "calm"); // sees and hears the player
    // The player slips into the wardrobe right next to them and goes silent.
    p.hidingSpot = "hall-wardrobe-east";
    p.x = 7.6;
    p.noiseM = 0;
    run(ghost, config.ghost.parts.calm.huntSec, "calm");
    expect(log.hits).toEqual(["a"]);
  });

  it("opens closed doors it walks through", () => {
    const { world, open } = makeWorld([]);
    const ghost = new Ghost(nav, world, { x: 0, z: 3 });
    run(ghost, 0.05, "calm");
    (ghost as unknown as { setGoal(p: { x: number; z: number }): void }).setGoal({ x: 0, z: -6 });
    (ghost as unknown as { state: string }).state = "investigate";
    run(ghost, 6, "calm");
    expect(open.has("hall-corridor")).toBe(true);
  });

  it("freezes for 3 s when it walks onto a salt line, and the line is used up", () => {
    const { world, log } = makeWorld([]);
    const ghost = new Ghost(nav, world, { x: 0, z: 9 });
    run(ghost, 0.05, "calm");
    // A line across the hall between the ghost and its goal at z 3.
    log.salt.push(saltLineInFront(0, 7, 0));
    (ghost as unknown as { setGoal(p: { x: number; z: number }): void }).setGoal({ x: 0, z: 3 });
    (ghost as unknown as { state: string }).state = "investigate";
    let t = 0;
    while (!ghost.frozen && t < 5) {
      ghost.update(SIM_DT, "calm", 4);
      t += SIM_DT;
    }
    expect(ghost.frozen).toBe(true);
    expect(log.salt).toHaveLength(0);
    const stuckAt = ghost.z;
    run(ghost, config.salt.ghostFreezeSec - 0.2, "calm");
    expect(ghost.z).toBeCloseTo(stuckAt, 5);
    run(ghost, 1, "calm");
    expect(ghost.frozen).toBe(false);
    expect(ghost.z).toBeLessThan(stuckAt - 0.3); // walking on again
  });

  it("goes to the altar during the ritual and hunts every 15 s, whatever the part of the night (GDD 11, 12.4)", () => {
    const { world, log } = makeWorld([]);
    const altar = { x: 5, z: -10 };
    log.ritual = altar;
    const ghost = new Ghost(nav, world, { x: 0, z: -2 });
    run(ghost, config.ghost.ritualBetweenHuntsSec - 1, "calm");
    expect(log.events).toEqual([]);
    expect(Math.hypot(ghost.x - altar.x, ghost.z - altar.z)).toBeLessThan(1);
    run(ghost, 1.5, "calm");
    expect(log.events).toEqual(["warning"]);
  });

  it("appears 6 to 10 m from a Summoned victim and hunts at once, with no silence first (GDD 14.2)", () => {
    const victim = player({ id: "a", x: 3, z: 6, flashlightOn: true });
    const { world, log } = makeWorld([victim]);
    const ghost = new Ghost(nav, world, { x: -5, z: 9 });
    run(ghost, 1, "calm");
    expect(ghost.summonable).toBe(true);
    expect(ghost.summon(victim, summonSpots({ ...victim, yaw: 0 }))).toBe(true);
    const d = Math.hypot(ghost.x - victim.x, ghost.z - victim.z);
    expect(d).toBeGreaterThan(config.powers.summon.spawnMinM - 1);
    expect(d).toBeLessThan(config.powers.summon.spawnMaxM + 1);
    expect(log.events).toEqual(["start"]);
    expect(ghost.summonable).toBe(false);
    for (let t = 0; t < 15 && log.hits.length === 0; t += SIM_DT) ghost.update(SIM_DT, "calm", 4);
    expect(log.hits).toEqual(["a"]);
  });

  it("moves faster in a blackout (GDD 14.2)", () => {
    const far = { x: 6, z: -11 };
    const timeTo = (speed: number) => {
      const victim = player({ id: "a", x: far.x, z: far.z, noiseM: 100 });
      const { world, log } = makeWorld([victim]);
      log.speed = speed;
      const ghost = new Ghost(nav, world, { x: -5, z: 9 });
      run(ghost, 0.1, "calm");
      expect(ghost.summon(victim, [{ x: -5, z: 9 }])).toBe(true);
      let t = 0;
      for (; t < 30 && log.hits.length === 0; t += SIM_DT) ghost.update(SIM_DT, "calm", 4);
      return t;
    };
    expect(timeTo(config.ghost.blackoutSpeedMult)).toBeLessThan(timeTo(1));
  });

  it("is gone at dawn", () => {
    const { world } = makeWorld([]);
    const ghost = new Ghost(nav, world, { x: 0, z: 3 });
    run(ghost, 1, "calm");
    run(ghost, 0.05, "dawn");
    expect(ghost.state).toBe("gone");
  });
});

describe.each([
  ["the one-floor test map", map],
  ["the full hotel", marrowHotelGreybox],
] as const)("ghost never gets stuck on %s (PRD Phase 2: 20 test runs)", (_name, m) => {
  it("keeps moving through 20 nights with wandering players", async () => {
    const nav = await NavMap.create(m);
    const physics = new PhysicsWorld(m);
    const nightSec = 6 * 60; // shortened nights keep the test fast; every part still occurs
    for (let run = 0; run < 20; run++) {
      const bodies = m.spawns.slice(0, 3).map((s, i) => ({
        id: `p${i}`,
        move: initialMoveState(s.x, s.z),
        collide: physics.addBody().collide,
        yaw: Math.random() * Math.PI * 2,
        turnIn: 0,
      }));
      const players = bodies.map((b) => player({ id: b.id, x: b.move.x, z: b.move.z, noiseM: config.ghost.hearingM.walk }));
      const { world } = makeWorld(players, m, physics);
      // Caught players are not downed here (immune for one tick), so the ghost keeps hunting all night.
      world.hit = (id) => {
        players.find((q) => q.id === id)!.immune = true;
      };
      const ghost = new Ghost(nav, world, nav.randomPoint());

      let lastMoveAt = 0;
      let last = { x: ghost.x, z: ghost.z };
      let longestStill = 0;
      for (let t = 0; t < nightSec; t += SIM_DT) {
        for (const [i, b] of bodies.entries()) {
          b.turnIn -= SIM_DT;
          if (b.turnIn <= 0) {
            b.yaw = Math.random() * Math.PI * 2;
            b.turnIn = 1 + Math.random() * 3;
          }
          const input: MoveInput = { seq: 0, forward: 1, right: 0, run: false, crouch: false, yaw: b.yaw, pitch: 0 };
          b.move = stepMovement(b.move, input, SIM_DT, b.collide);
          players[i]!.x = b.move.x;
          players[i]!.z = b.move.z;
          players[i]!.immune = false;
        }
        ghost.update(SIM_DT, nightPart(t, nightSec), 4);

        const moving = ghost.state === "wander" || ghost.state === "investigate" || ghost.state === "hunt";
        if (!moving || Math.hypot(ghost.x - last.x, ghost.z - last.z) > 0.5) {
          last = { x: ghost.x, z: ghost.z };
          lastMoveAt = t;
        }
        longestStill = Math.max(longestStill, t - lastMoveAt);
      }
      // Pauses (looking around, inspecting a hiding spot) last a few seconds; never 10 s.
      expect(longestStill, `night ${run}`).toBeLessThan(10);
    }
  }, 120000);
});

// A strip between the Bridal Suite's bed and its west wall is cut off from the rest of the floor: the
// ghost could end up there (gliding to a player, or reappearing) and stood still until the next hunt.
describe("ghost and dead ends", () => {
  const pocket = { x: 91.9, z: 17 };
  let hotel: NavMap;
  let walls: PhysicsWorld;
  beforeAll(async () => {
    hotel = await NavMap.create(marrowHotelGreybox);
    walls = new PhysicsWorld(marrowHotelGreybox);
  });
  const out = (g: { x: number; z: number }) => hotel.path(g, hotel.closest(marrowHotelGreybox.spawns[0]!)).length > 0;

  /** Runs the ghost from the pocket; returns when it was free, checking that no step crosses a wall. */
  function escape(ghost: Ghost, part: NightPart, seconds: number): number {
    for (let t = 0; t < seconds; t += SIM_DT) {
      const was = { x: ghost.x, z: ghost.z };
      ghost.update(SIM_DT, part, 4);
      expect(walls.lineOfSight(was, ghost, 1.5)).toBe(true);
      if (out(ghost)) return t;
    }
    return Infinity;
  }

  it("the pocket is a real dead end (or these tests prove nothing)", () => {
    expect(Math.hypot(hotel.closest(pocket).x - pocket.x, hotel.closest(pocket).z - pocket.z)).toBeLessThan(0.05);
    expect(out(pocket)).toBe(false);
  });

  it("wandering, it gets out by itself", () => {
    const { world } = makeWorld([player({ id: "a", x: -3, z: 9.5 })], marrowHotelGreybox, walls);
    const ghost = new Ghost(hotel, world, pocket);
    expect(escape(ghost, "calm", 10)).toBeLessThan(10);
  });

  it("hearing someone it cannot walk to from there, it still gets out", () => {
    const { world } = makeWorld([player({ id: "a", x: 97, z: 12, noiseM: 16 })], marrowHotelGreybox, walls);
    const ghost = new Ghost(hotel, world, pocket);
    expect(escape(ghost, "calm", 10)).toBeLessThan(10);
  });

  it("hunting with nobody there, it gets out", () => {
    const { world } = makeWorld([player({ id: "a", x: -3, z: 9.5 })], marrowHotelGreybox, walls);
    const ghost = new Ghost(hotel, world, pocket);
    ghost.debugHuntIn(0);
    ghost.update(SIM_DT, "restless", 4);
    ghost.debugHuntIn(0);
    expect(escape(ghost, "restless", 12)).toBeLessThan(12);
  });

  it("still catches a player standing in the pocket", () => {
    const { world, log } = makeWorld([player({ id: "a", ...pocket, noiseM: 8 })], marrowHotelGreybox, walls);
    const ghost = new Ghost(hotel, world, { x: 96, z: 16 });
    ghost.update(SIM_DT, "calm", 4);
    ghost.debugHuntIn(0);
    for (let t = 0; t < 20 && log.hits.length === 0; t += SIM_DT) ghost.update(SIM_DT, "calm", 4);
    expect(log.hits).toEqual(["a"]);
  });

  it("random places never are dead ends, even asked for from inside one", () => {
    const real = hotel as unknown as { anyPoint(): { x: number; z: number } };
    const any = real.anyPoint.bind(hotel);
    let n = 0;
    // Every other place offered is the pocket, or its edge (near enough to the open floor to look reachable).
    real.anyPoint = () => (n++ % 2 === 0 ? (n % 4 === 1 ? { ...pocket } : { x: 92.2, z: 16.1 }) : any());
    try {
      for (const from of [undefined, marrowHotelGreybox.ghostStart!, pocket]) {
        for (let i = 0; i < 40; i++) expect(out(hotel.randomPoint(from))).toBe(true);
      }
    } finally {
      delete (hotel as unknown as { anyPoint?: unknown }).anyPoint;
    }
  });

  it("shut in with the basement locked, it never picks a place behind the door", async () => {
    const locked = await NavMap.create(marrowHotelGreybox, [marrowHotelGreybox.relicDoor!]);
    for (let i = 0; i < 100; i++) {
      const p = locked.randomPoint(pocket);
      expect(locked.path(p, locked.closest(marrowHotelGreybox.spawns[0]!)).length).toBeGreaterThan(0);
    }
  });
});
