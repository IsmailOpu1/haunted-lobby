import { config, ghostParams, normalizeAngle, type DoorDef, type GhostDifficulty, type HidingSpotDef, type NightPart } from "@haunted/shared";
import type { NavMap, Point } from "./navmap.ts";

// The ghost (GDD Section 12). Runs only on the server. It knows only what its senses tell it.

export type GhostState = "asleep" | "wander" | "investigate" | "prehunt" | "hunt" | "retreat" | "gone";

/** What the ghost may sense about a player this tick. */
export interface GhostTarget {
  id: string;
  x: number;
  z: number;
  health: "alive" | "downed" | "dead";
  hidingSpot: string | null;
  flashlightOn: boolean;
  /** How far this player's noise carried this tick (movement, breathing while hidden). */
  noiseM: number;
  /** Recently revived players cannot be hit (GDD Section 7). */
  immune: boolean;
}

export interface GhostWorld {
  players(): GhostTarget[];
  lineOfSight(a: Point, b: Point, height: number): boolean;
  /** Real distance between two places, through floors when they are on different ones. */
  distance(a: Point, b: Point): number;
  doors: DoorDef[];
  isDoorOpen(id: string): boolean;
  openDoor(id: string): void;
  hidingSpots: HidingSpotDef[];
  /** Noises not made by a player's body this tick, for example a door slamming. */
  takeNoises(): { x: number; z: number; radiusM: number }[];
  /** The ghost caught this player. */
  hit(playerId: string): void;
  /** Hunt warning (2 s of silence), hunt start and hunt end. */
  huntEvent(phase: "warning" | "start" | "end"): void;
  /** The altar while the ritual runs, else null: the ghost then keeps coming to the Ritual Room (GDD 11). */
  ritualAt(): Point | null;
  /** If a salt line is under the ghost, removes it and returns true (GDD 8.3). */
  takeSaltAt(x: number, z: number): boolean;
  /** How much faster than usual the ghost moves (in a blackout, GDD 14.2). */
  speedMult(): number;
}

const ARRIVE_M = 0.15;
const SIGHT_HEIGHT_M = 1.5;
const WANDER_PAUSE_SEC = 1.5;
/** A Summon spot counts only if the walkable floor is this close to it (not inside a wall or another room). */
const SUMMON_SNAP_M = 0.75;

export class Ghost {
  state: GhostState = "asleep";
  x: number;
  z: number;
  yaw = 0;
  /** Times the ghost had to give up a route because it stopped making progress (tests watch this). */
  stuckCount = 0;

  private path: Point[] = [];
  private goal: Point | null = null;
  private stateTimer = 0;
  private huntTimer = 0;
  private repathTimer = 0;
  private pauseTimer = 0;
  private targetId: string | null = null;
  private lastKnown: Point | null = null;
  private checkedSpots = new Set<string>();
  private inspecting: { spot: HidingSpotDef; timeLeft: number } | null = null;
  /** A hiding spot the ghost is walking to so it can look inside. */
  private pendingInspect: HidingSpotDef | null = null;
  private frozenLeft = 0;
  private lastInvestigated: Point | null = null;
  private ignoreTimer = 0;
  /** Time between hunts for the current part of the night, set every update. */
  private betweenHuntsSec: number = config.ghost.parts.calm.betweenHuntsSec;
  private progressAnchor: Point;
  private progressTimer = 0;
  /** How long a hunt lasts in the current part of the night, set every update (for a Summon). */
  private huntSec: number = config.ghost.parts.calm.huntSec;

  constructor(private nav: NavMap, private world: GhostWorld, start: Point, private difficulty: GhostDifficulty = "normal") {
    const p = nav.closest(start);
    this.x = p.x;
    this.z = p.z;
    this.progressAnchor = { ...p };
  }

  /** Walks by a new navmesh from now on (the relic door opened), keeping its current goal. */
  setNav(nav: NavMap) {
    this.nav = nav;
    if (this.goal) this.path = this.nav.path(this, this.goal);
  }

  /** The ghost can be seen only while it hunts. */
  get visible(): boolean {
    return this.state === "hunt";
  }

  get hunting(): boolean {
    return this.state === "hunt";
  }

  update(dt: number, part: NightPart, playerCount: number) {
    if (part === "dawn") {
      if (this.state === "hunt" || this.state === "prehunt") this.world.huntEvent("end");
      this.state = "gone";
      return;
    }
    if (part === "quiet") {
      this.state = "asleep";
      return;
    }
    const base = ghostParams(part, this.difficulty, playerCount);
    const mult = this.world.speedMult();
    const params = { ...base, wander: base.wander * mult, hunt: base.hunt * mult };
    this.huntSec = params.huntSec;
    // During the ritual it hunts with only short breaks, whatever the part of the night (GDD 12.4).
    const ritual = this.world.ritualAt();
    this.betweenHuntsSec = ritual ? config.ghost.ritualBetweenHuntsSec : params.betweenHuntsSec;
    if (ritual && this.huntTimer > this.betweenHuntsSec) this.huntTimer = this.betweenHuntsSec;
    if (this.state === "asleep") {
      this.state = "wander";
      this.huntTimer = params.betweenHuntsSec;
    }

    if (this.state === "wander" || this.state === "investigate" || this.state === "retreat") {
      this.huntTimer -= dt;
    }

    // Frozen on salt: no moving and no catching, but the hunt clock keeps running (GDD 8.3).
    if (this.frozenLeft > 0) {
      this.frozenLeft -= dt;
      if (this.state === "hunt") {
        this.stateTimer -= dt;
        if (this.stateTimer <= 0) this.endHunt();
      }
      return;
    }

    switch (this.state) {
      case "wander":
      case "investigate":
        this.updateCalm(dt, params.wander);
        if (this.huntTimer <= 0) {
          this.state = "prehunt";
          this.stateTimer = config.ghost.preHuntSilenceSec;
          this.world.huntEvent("warning");
        }
        break;
      case "prehunt":
        this.stateTimer -= dt;
        if (this.stateTimer <= 0) this.startHunt(params.huntSec);
        break;
      case "hunt":
        this.stateTimer -= dt;
        this.updateHunt(dt, params.hunt);
        if (this.state === "hunt" && this.stateTimer <= 0) this.endHunt();
        break;
      case "retreat":
        this.stateTimer -= dt;
        if (this.stateTimer <= 0) this.reappear();
        break;
    }
    this.openNearbyDoors();
    if (this.state !== "retreat" && this.world.takeSaltAt(this.x, this.z)) {
      this.frozenLeft = config.salt.ghostFreezeSec;
    }
  }

  /** True while frozen by salt. */
  get frozen(): boolean {
    return this.frozenLeft > 0;
  }

  /** Whether a possessed player can Summon it now: only while it wanders, not mid-hunt or away (GDD 14.2). */
  get summonable(): boolean {
    return this.state === "wander" || this.state === "investigate";
  }

  /**
   * Summoned on a victim (GDD 14.2): it appears at the first of `spots` it can stand on and reach
   * the victim from, and hunts straight away, with no silence before. Returns false if no spot works.
   */
  summon(victim: { id: string; x: number; z: number }, spots: Point[]): boolean {
    if (!this.summonable) return false;
    return this.appearAndHunt(victim, spots);
  }

  /**
   * A wrong offering on the altar (GDD 26.13): the ghost hunts the one who offered at once,
   * whatever it was doing, unless it sleeps, has gone at dawn, or already hunts.
   */
  huntNow(victim: { id: string; x: number; z: number }, spots: Point[]): boolean {
    if (this.state === "hunt") return true;
    if (this.state === "asleep" || this.state === "gone") return false;
    return this.appearAndHunt(victim, spots);
  }

  private appearAndHunt(victim: { id: string; x: number; z: number }, spots: Point[]): boolean {
    for (const spot of spots) {
      const p = this.nav.closest(spot);
      if (Math.hypot(p.x - spot.x, p.z - spot.z) > SUMMON_SNAP_M) continue;
      const path = this.nav.path(p, this.nav.closest(victim));
      if (path.length === 0) continue;
      this.x = p.x;
      this.z = p.z;
      this.yaw = Math.atan2(-(victim.x - p.x), -(victim.z - p.z));
      this.progressAnchor = { ...p };
      this.progressTimer = 0;
      this.startHunt(this.huntSec);
      this.targetId = victim.id;
      this.lastKnown = { x: victim.x, z: victim.z };
      this.setGoal(this.lastKnown);
      return true;
    }
    return false;
  }

  /** Test shortcut (HAUNTED_DEBUG only): send the ghost away (ending any hunt), or let it come back. */
  debugPause(paused: boolean) {
    if (paused) this.update(0, "dawn", 0);
    else this.state = "asleep";
  }

  /** Test shortcut (HAUNTED_DEBUG only): start the hunt countdown from this many seconds. */
  /** The ghost is hunting or about to (the silence before a hunt): no meeting may start (GDD 16.1). */
  get huntingOrAbout(): boolean {
    return this.state === "hunt" || this.state === "prehunt";
  }

  /** After a meeting: no hunt for graceSec (GDD 12). */
  afterMeeting(graceSec: number) {
    this.huntTimer = Math.max(this.huntTimer, graceSec);
  }

  debugHuntIn(seconds: number) {
    this.huntTimer = seconds;
  }

  // ---------- Senses (GDD Section 12.2) ----------

  /** Players the ghost can see or hear right now, with where it thinks they are. */
  private perceive(): GhostTarget[] {
    const found: GhostTarget[] = [];
    const halfFov = ((config.ghost.sightFovDeg / 2) * Math.PI) / 180;
    for (const p of this.world.players()) {
      if (p.health !== "alive") continue;
      const dist = this.world.distance(p, this);
      if (dist <= p.noiseM) {
        found.push(p);
        continue;
      }
      if (p.hidingSpot) continue; // hiding blocks sight completely
      const sightM = p.flashlightOn ? config.ghost.sightM.flashlightOn : config.ghost.sightM.flashlightOff;
      if (dist > sightM) continue;
      const angleTo = Math.atan2(-(p.x - this.x), -(p.z - this.z));
      if (Math.abs(normalizeAngle(angleTo - this.yaw)) > halfFov) continue;
      if (this.world.lineOfSight(this, p, SIGHT_HEIGHT_M)) found.push(p);
    }
    return found;
  }

  private hearNoise(): Point | null {
    let nearest: Point | null = null;
    let best = Infinity;
    for (const n of this.world.takeNoises()) {
      const d = this.world.distance(n, this);
      if (d <= n.radiusM && d < best) {
        best = d;
        nearest = { x: n.x, z: n.z };
      }
    }
    return nearest;
  }

  // ---------- Wander and Investigate ----------

  private updateCalm(dt: number, speed: number) {
    const noticed = this.perceive();
    const noise = this.hearNoise();
    let clue: Point | null = noticed.length > 0 ? this.nearest(noticed) : noise;
    if (this.ignoreTimer > 0) {
      this.ignoreTimer -= dt;
      const near = clue && this.lastInvestigated && Math.hypot(clue.x - this.lastInvestigated.x, clue.z - this.lastInvestigated.z) < config.ghost.investigateIgnoreRadiusM;
      if (near) clue = null;
    }
    if (clue) {
      // Go to where something was noticed, then look around (GDD 12.1 Investigate).
      if (this.state !== "investigate" || !this.goal || Math.hypot(clue.x - this.goal.x, clue.z - this.goal.z) > 1) {
        this.state = "investigate";
        this.setGoal(clue);
        this.pauseTimer = 0;
      }
    }

    if (this.pauseTimer > 0) {
      this.pauseTimer -= dt;
      return;
    }
    if (!this.goal) this.setGoal(this.roamPoint());
    if (this.moveAlongPath(dt, speed)) {
      // Arrived.
      this.goal = null;
      if (this.state === "investigate") {
        this.state = "wander";
        this.pauseTimer = config.ghost.investigateLookSec;
        this.lastInvestigated = { x: this.x, z: this.z };
        this.ignoreTimer = config.ghost.investigateLookSec + config.ghost.investigateCooldownSec;
      } else {
        this.pauseTimer = WANDER_PAUSE_SEC;
      }
    }
  }

  // ---------- Hunt (GDD Sections 12.1 and 12.2) ----------

  private startHunt(huntSec: number) {
    this.state = "hunt";
    this.stateTimer = huntSec;
    this.targetId = null;
    this.lastKnown = null;
    this.checkedSpots.clear();
    this.inspecting = null;
    this.goal = null;
    this.path = [];
    this.world.huntEvent("start");
  }

  private endHunt() {
    this.world.huntEvent("end");
    this.state = "retreat";
    this.stateTimer = config.ghost.retreatSec;
    // The next hunt is counted from the end of this one, including the retreat.
    this.huntTimer = this.betweenHuntsSec;
    this.pendingInspect = null;
    this.targetId = null;
    this.inspecting = null;
    this.goal = null;
    this.path = [];
  }

  private updateHunt(dt: number, speed: number) {
    const players = this.world.players();
    const perceived = this.perceive();

    if (perceived.length > 0) {
      const target = this.nearest(perceived);
      this.targetId = target.id;
      this.lastKnown = { x: target.x, z: target.z };
      this.inspecting = null;
      this.repathTimer -= dt;
      if (this.repathTimer <= 0 || !this.goal) {
        this.setGoal(this.lastKnown);
        this.repathTimer = config.ghost.repathSec;
      }
    }

    // Catch: a perceived, standing, not-immune target within reach (GDD Section 7).
    const target = players.find((p) => p.id === this.targetId);
    if (target && target.health === "alive" && !target.hidingSpot && !target.immune) {
      if (this.world.distance(target, this) <= config.ghost.catchRangeM) {
        this.world.hit(target.id);
        this.endHunt();
        return;
      }
    }

    if (this.inspecting) {
      this.inspecting.timeLeft -= dt;
      if (this.inspecting.timeLeft <= 0) {
        const spot = this.inspecting.spot;
        this.inspecting = null;
        const hidden = players.find((p) => p.hidingSpot === spot.id && p.health === "alive" && !p.immune);
        if (hidden) {
          this.world.hit(hidden.id);
          this.endHunt();
        }
      }
      return;
    }

    if (perceived.length === 0 && !this.goal) {
      if (this.lastKnown) {
        // Lost them where they were last seen: check nearby hiding spots (GDD 12.1).
        const spot = this.nextSpotToCheck(this.lastKnown);
        if (spot) {
          this.checkedSpots.add(spot.id);
          this.setGoal(spot.exit);
          this.pendingInspect = spot;
        } else {
          this.lastKnown = null;
          this.setGoal(this.roamPoint());
        }
      } else {
        this.setGoal(this.roamPoint());
      }
    }

    // A player it sees but cannot walk to (squeezed between furniture, closer than closeInM): it
    // glides straight at them for the last stretch, through the furniture. It sees them, so no wall
    // is in the way; without this a narrow gap would be a place the ghost can never catch you.
    if (perceived.length > 0 && target && this.path.length === 0) {
      const d = this.world.distance(target, this);
      if (d > config.ghost.catchRangeM && d <= config.ghost.closeInM) {
        const step = Math.min(speed * dt, d);
        const dx = (target.x - this.x) / d;
        const dz = (target.z - this.z) / d;
        this.x += dx * step;
        this.z += dz * step;
        this.yaw = Math.atan2(-dx, -dz);
        return;
      }
    }

    // On arrival at the last known position, the next tick picks a hiding spot to check.
    if (this.moveAlongPath(dt, speed)) {
      this.goal = null;
      if (this.pendingInspect) {
        this.inspecting = { spot: this.pendingInspect, timeLeft: config.ghost.hidingCheckSec };
        this.pendingInspect = null;
      }
    }
  }

  private nextSpotToCheck(near: Point): HidingSpotDef | null {
    if (this.checkedSpots.size >= config.ghost.hidingChecks) return null;
    let best: HidingSpotDef | null = null;
    let bestDist = Infinity;
    for (const s of this.world.hidingSpots) {
      if (this.checkedSpots.has(s.id)) continue;
      const d = Math.hypot(s.x - near.x, s.z - near.z);
      if (d <= config.ghost.hidingCheckRadiusM && d < bestDist) {
        best = s;
        bestDist = d;
      }
    }
    return best;
  }

  // ---------- Retreat ----------

  /** After retreating, the ghost comes back somewhere away from every player. */
  private reappear() {
    const players = this.world.players().filter((p) => p.health !== "dead");
    let spot = this.nav.randomPoint(this);
    for (let i = 0; i < 20; i++) {
      const far = players.every((p) => this.world.distance(p, spot) >= config.ghost.reappearMinDistM);
      if (far) break;
      spot = this.nav.randomPoint(this);
    }
    this.x = spot.x;
    this.z = spot.z;
    this.progressAnchor = { ...spot };
    this.progressTimer = 0;
    this.state = "wander";
    this.goal = null;
    this.path = [];
  }

  // ---------- Movement ----------

  /** Where to go with nothing noticed: anywhere, or the altar while the ritual runs. */
  private roamPoint(): Point {
    return this.world.ritualAt() ?? this.nav.randomPoint(this);
  }

  private setGoal(p: Point) {
    const goal = this.nav.closest(p);
    this.goal = goal;
    this.path = this.nav.path(this, goal);
    if (this.path.length === 0 && Math.hypot(goal.x - this.x, goal.z - this.z) > ARRIVE_M) {
      // Somewhere too narrow to walk (a player squeezed between furniture): get as close as it can.
      this.path = this.nav.path(this, goal, config.ghost.closeInM);
      const end = this.path[this.path.length - 1];
      if (end) this.goal = { x: end.x, z: end.z };
    }
    if (this.path.length === 0 && Math.hypot(this.goal.x - this.x, this.goal.z - this.z) > ARRIVE_M) {
      // Unreachable: glide out if it is shut in itself, else forget it and pick something else next tick.
      this.goal = this.wayOut();
      if (this.goal) this.path = [this.goal];
    }
  }

  /**
   * Shut in by furniture (it glided in to a player, see updateHunt): the nearest open floor it can
   * glide straight back out to, with no wall in the way. Null when it is not shut in.
   */
  private wayOut(): Point | null {
    if (this.nav.leadsHome(this)) return null;
    return this.nav.wayOut(this, config.ghost.wayOutM, (to) => this.world.lineOfSight(this, to, SIGHT_HEIGHT_M));
  }

  /** Moves toward the goal. Returns true when it arrives. */
  private moveAlongPath(dt: number, speed: number): boolean {
    if (!this.goal) return false;
    let budget = speed * dt;
    while (budget > 0 && this.path.length > 0) {
      const next = this.path[0]!;
      if (next.jump) {
        // The same real place on the next floor: no walking needed.
        this.x = next.x;
        this.z = next.z;
        this.path.shift();
        this.progressAnchor = { x: this.x, z: this.z };
        continue;
      }
      const dx = next.x - this.x;
      const dz = next.z - this.z;
      const d = Math.hypot(dx, dz);
      if (d > 1e-6) this.yaw = Math.atan2(-dx, -dz);
      if (d <= budget) {
        this.x = next.x;
        this.z = next.z;
        this.path.shift();
        budget -= d;
      } else {
        this.x += (dx / d) * budget;
        this.z += (dz / d) * budget;
        budget = 0;
      }
    }
    this.checkProgress(dt);
    if (this.path.length === 0) return true;
    return false;
  }

  /** If the ghost stops making progress, it drops its route instead of standing stuck. */
  private checkProgress(dt: number) {
    this.progressTimer += dt;
    if (Math.hypot(this.x - this.progressAnchor.x, this.z - this.progressAnchor.z) > 0.5) {
      this.progressAnchor = { x: this.x, z: this.z };
      this.progressTimer = 0;
    } else if (this.progressTimer > config.ghost.stuckSec) {
      this.stuckCount++;
      this.progressTimer = 0;
      this.goal = null;
      this.path = [];
    }
  }

  private openNearbyDoors() {
    if (this.state === "asleep" || this.state === "gone" || this.state === "retreat") return;
    for (const door of this.world.doors) {
      if (this.world.isDoorOpen(door.id)) continue;
      if (Math.hypot(door.x - this.x, door.z - this.z) <= config.ghost.doorOpenRangeM) this.world.openDoor(door.id);
    }
  }

  private nearest<T extends Point>(list: T[]): T {
    let best = list[0]!;
    let bestDist = Infinity;
    for (const p of list) {
      const d = Math.hypot(p.x - this.x, p.z - this.z);
      if (d < bestDist) {
        best = p;
        bestDist = d;
      }
    }
    return best;
  }
}
