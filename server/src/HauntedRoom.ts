import { Room, type Client } from "colyseus";
import {
  assignTasks,
  versionProblem,
  takenTasks,
  calibrateNormal,
  ghostOnSalt,
  normalizeAngle,
  saltLineInFront,
  circleNeeded,
  classifyVoice,
  cleanPlayerName,
  config,
  generateRoomCode,
  ghostHearRangeM,
  playbackBoost,
  speakingLevel,
  voiceVolume,
  type VoiceLevel,
  initialMoveState,
  initPhysics,
  nightPart,
  pickRelicSpots,
  searchPlaces,
  ritualRatePct,
  nearestRoom,
  matchResult,
  pickPossessed,
  possessedCount,
  inPhotoFrame,
  countVotes,
  OUIJA_UNKNOWN,
  wispCollide,
  wispFloor,
  meetingBlocked,
  meetingStepSec,
  nextMeetingStep,
  SKIP,
  type MeetingStep,
  altarStands,
  clueStations,
  dealClueTasks,
  otherSuspect,
  pickMystery,
  type SuspectDef,
  changeSettings,
  dealCharacters,
  presetSettings,
  settingsCode,
  standardSettings,
  type MatchSettings,
  type DevelopedPhoto,
  POWER_KINDS,
  powerCooldownSec,
  powerUnlocked,
  summonSpots,
  type PowerKind,
  type PowerStatus,
  type Role,
  type Stage,
  worldDistance,
  PhysicsWorld,
  sanitizeInput,
  SIM_DT,
  stepMovement,
  type CollideFn,
  type GhostView,
  type Health,
  type JoinOptions,
  type MapData,
  type TaskStationDef,
  type MoveInput,
  type MoveMode,
  type MoveState,
  type PlayerAction,
  type ItemKind,
  type HandMove,
  type ItemNear,
  type LetterLook,
  type MirrorLook,
  type PianoLook,
  type ClockLook,
  type PlugLook,
  type TrunkLook,
  type FuseLook,
  type SafeLook,
  type GuestLook,
  type RosesLook,
  type FurnaceLook,
  type TaskLook,
  type RelicNear,
  type RelicStatus,
  type RosterEntry,
  type ServerMessages,
  type TaskEntry,
} from "@haunted/shared";
import { defaultMap } from "@haunted/maps";
import { Ghost, type GhostTarget, type GhostWorld } from "./sim/ghost.ts";
import { appendFile, mkdir } from "node:fs/promises";
import { awards, matchLog, NightRecord, SKIP_VOTE, timeline, type Cast } from "./nightRecord.ts";
import { NavMap } from "./sim/navmap.ts";
import { createTrick, type GhostTrick } from "./sim/tricks.ts";
import { Door, GameState, Player, Relic, SaltJar, SaltLine, SearchPlace, TaskStation } from "./state.ts";
import { NoVoice, type VoiceBackend } from "./voice/backend.ts";
import { liveKitFromEnv } from "./voice/livekit.ts";
import { recordVoiceStart } from "./voice/status.ts";

// Codes in use by rooms on this server process. One process is enough for v1
// (PRD Section 9: one 2 vCPU server holds 5 rooms).
const activeCodes = new Set<string>();

function uniqueRoomCode(): string {
  let code = generateRoomCode();
  while (activeCodes.has(code)) code = generateRoomCode();
  activeCodes.add(code);
  return code;
}

/** Line of sight for a Summon and for a light on the possessed's eyes: eye height. */
const SUMMON_SIGHT_HEIGHT_M = 1.5;

/** Test-only shortcuts (skip time, get downed). Enabled only when the server is started with HAUNTED_DEBUG=1. */
const DEBUG = process.env.HAUNTED_DEBUG === "1";

/** A timed action a player is holding E for (GDD Sections 6 and 7). */
type Action =
  | { kind: "revive"; targetId: string; elapsed: number }
  | { kind: "hide"; spotId: string; elapsed: number }
  | { kind: "unhide"; elapsed: number }
  | { kind: "salt"; elapsed: number }
  | { kind: "breakDoor"; doorId: string; elapsed: number }
  | { kind: "fixFuse"; elapsed: number }
  | { kind: "cleanse"; elapsed: number }
  | { kind: "ringBell"; elapsed: number }
  | { kind: "report"; targetId: string; elapsed: number }
  | { kind: "placeRelic"; elapsed: number }
  | { kind: "offer"; relicId: string; elapsed: number };

/** Server-only data for one connected player. */
interface PlayerSim {
  move: MoveState;
  collide: CollideFn;
  removeBody: () => void;
  inputs: MoveInput[];
  /** Seconds of input this player may still apply (anti speed-hack, see tick()). */
  budget: number;
  /** How far this player's noise carried this tick (GDD Section 12.2). */
  noiseM: number;
  /** Seconds the ghost cannot hit this player after a revive. */
  immuneLeft: number;
  action: Action | null;
  breathLeft: number;
  flashlightBeforeDowned: boolean;
  // Voice (GDD Section 13).
  /** This player's normal speaking level from the mic check, or null before it. */
  normalDbfs: number | null;
  voiceLevel: VoiceLevel;
  /** Levels from the last levelHoldSec, so pauses between words do not cut the voice. */
  recentLevels: VoiceLevel[];
  /** How far the ghost hears this player's voice, refreshed with each voice update. */
  voiceNoiseM: number;
  micDeadSec: number;
  micLost: boolean;
  micCheck: { samples: number[]; elapsed: number } | null;
  // Tasks (GDD Section 9).
  /** workedSec: how long they have worked on it, all tries together; brought: how many of its errand's items are at it;
   * need: how many it needs tonight, rolled once between the errand's countMin and count (GDD 26.18). */
  tasks: { stationId: string; done: boolean; workedSec?: number; brought?: number; need?: number }[];
  /** Private (PRD 10.3): never put in the shared state. Everyone is an investigator until the countdown ends. */
  role: Role;
  /** Debug servers only: possessed whatever the count, to test alone. */
  wantsPossessed: boolean;
  // The possessed's powers (GDD 14). Private, like the role.
  /** Seconds of cooldown left for each power. */
  cooldowns: Record<PowerKind, number>;
  /** Seconds of curse glow left: a photo now would show the demon face (GDD 15.2). */
  curseLeft: number;
  /** Night time this player was last hit by the ghost, and last trapped by a slammed door (GDD 14.3). */
  hitAt: number;
  trappedAt: number;
  /** Where this player was when a meeting pulled them to the table, to go back after (GDD 16.3). */
  beforeMeeting: { x: number; z: number; hidingSpot: string } | null;
  /** This Wisp pushed the planchette in this meeting already (GDD 17). */
  ouijaPushed: boolean;
  /** Clues this possessed player has altered (GDD 26.13). */
  cluesAltered: number;
  /** What is in their hand: an item id, "salt", "camera", "relic" or "" (GDD 26.18). Others see only its kind. */
  held: string;
  /** The camera in their hand is at their eye (a look). */
  raised: boolean;
  /** The minigame open right now (a task, or taking a relic from a spot), and for how long. */
  /**
   * The task or search open in the player's hands. stationId is the task station, or the place
   * being searched. `found` is set once a search reaches the place that hides the relic.
   */
  task: { kind: "task" | "relic"; stationId: string; elapsed: number; noiseAt: number; found?: boolean } | null;
}

/** Where a relic really is. Only the server knows (PRD 10.3); clients learn it only up close. */
interface RelicSim {
  id: string;
  /** The hiding spot it is in, or the spot it was taken from. */
  spotId: string;
  /** The place in the spot's group it hides in (GDD 26.5); the spot's own id for a spot with one place. */
  placeId: string;
  x: number;
  z: number;
  status: RelicStatus;
}

/** A fetched item and where it really is (GDD 26.18). Server only: clients learn of their own, and those near them. */
interface ItemSim {
  id: string;
  kind: ItemKind;
  /** The session that has it, or "" when it lies on the floor at x, z. */
  owner: string;
  x: number;
  z: number;
  /** Where it first lay: it goes back there if its owner leaves. */
  homeX: number;
  homeZ: number;
  /** How high it lies: 0 once it has been dropped. */
  heightM: number;
  homeHeightM: number;
  /** How long it has lain where somebody dropped it. */
  lostSec: number;
}

/** Ear height for walls between two players' voices (also used for camera line of sight). */
const VOICE_SIGHT_HEIGHT_M = 1.6;

/** A Spirit Camera photo: who was in the frame and whether each shows as cursed. */
/** A photo as taken: names are kept, so it still develops if someone leaves or dies (GDD 15.2). */
interface PhotoRecord {
  photo: DevelopedPhoto;
  developed: boolean;
}

const ACTION_SECONDS: Record<Action["kind"], number> = {
  revive: config.health.reviveSec,
  hide: config.movement.hideEnterExitSec,
  unhide: config.movement.hideEnterExitSec,
  salt: config.salt.placeSec,
  placeRelic: config.relics.placeSec,
  breakDoor: config.powers.slamDoor.breakSec,
  fixFuse: config.powers.blackout.fuseFixSec,
  cleanse: config.taint.cleanseSec,
  ringBell: config.meetings.bellHoldSec,
  report: config.meetings.reportHoldSec,
  offer: config.mystery.offerHoldSec,
};

export class HauntedRoom extends Room<{ state: GameState }> {
  /** Creates the voice service for a room. Tests replace this with a fake. */
  static voiceFactory: (voiceRoomName: string) => VoiceBackend = (name) => liveKitFromEnv(name) ?? new NoVoice();
  /**
   * Where match log records go (PRD 10.6): one MATCHLOG line in the server output (Render keeps
   * it in its logs) and a line in logs/matches.jsonl (Render's disk is wiped on deploy). Tests
   * replace it; under Vitest nothing is written.
   */
  static matchLogSink: (record: object) => void = (record) => {
    if (process.env.VITEST) return;
    const line = JSON.stringify(record);
    console.log(`MATCHLOG ${line}`);
    void mkdir("logs", { recursive: true })
      .then(() => appendFile("logs/matches.jsonl", `${line}\n`))
      .catch((err) => console.error("Match log file failed", err));
  };

  maxClients = config.players.max;
  state = new GameState();
  patchRate = 1000 / config.net.tickRate;

  private map: MapData = defaultMap;
  /** The lobby's settings (GDD 20): the host changes them before the countdown; they hold through rematches. */
  private settings: MatchSettings = standardSettings(defaultMap.id);
  /** The ghost's navmesh with the relic door as a wall, for each new night. */
  private lockedNav!: NavMap;
  private physics!: PhysicsWorld;
  private ghost!: Ghost;
  private sims = new Map<string, PlayerSim>();
  private spawnIndex = 0;
  private nightStarted = false;
  private overtimeUsed = 0;
  private noises: { x: number; z: number; radiusM: number }[] = [];
  /** Clients that currently know where the ghost is (so they get one "gone" message). */
  private seesGhost = new Set<string>();
  private voice: VoiceBackend = new NoVoice();
  private voiceTimer = 0;
  private saltCounter = 0;
  /** Spirit Camera photos, kept on the server until the next meeting shows them (Phase 6). */
  private photos: PhotoRecord[] = [];
  private relics: RelicSim[] = [];
  private items: ItemSim[] = [];
  private itemCounter = 0;
  /** A room for trying new tasks (debug servers only, GDD 26.18). */
  private trialTasks = false;
  /** Debug: tasks given from now on need this many of their errand's item (0: rolled). */
  private errandNeed = 0;
  /** How tasks being worked on look, by station: friends nearby see them (GDD 26.18). by: who works on it, or "". */
  private taskLooks = new Map<string, { by: string } & (LetterLook | MirrorLook | PianoLook | ClockLook | PlugLook | TrunkLook | RosesLook | FurnaceLook | FuseLook | SafeLook | GuestLook)>();
  /** The ghost's navmesh once the relic door is open (until then it walks one with the door as a wall). */
  private openNav: NavMap | null = null;
  /** This map's ghost trick, or null (GDD 12.5). */
  private trick: GhostTrick | null = null;
  private relicTimer = 0;
  /** Test shortcut (debug servers only): the ghost is sent away. */
  private ghostPaused = false;
  /** Debug: the night clock stands still, so dawn never comes. */
  private clockFrozen = false;
  /** How often each player has been possessed this session, for fair rotation (GDD 19). */
  private timesPossessed = new Map<string, number>();
  /** Debug servers only: everyone is possessed, so counting the living cannot end the match. */
  private noInvestigators = false;
  /** Someone was dealt the possessed role this night. */
  private possessedDealt = false;
  // Powers shared by the possessed team (GDD 14.2, 11).
  private blackoutUsed = false;
  private blackoutLeft = 0;
  private taintsUsed = 0;
  /** Who the ghost was in life tonight, known only to the server and the possessed (GDD 26.13). */
  private ghostSuspect: SuspectDef | null = null;
  /** Night time of the last Taint, or -Infinity. */
  private lastTaintAt = -Infinity;
  /** Seconds each slammed door stays locked. */
  private doorLocks = new Map<string, number>();
  private powerStatusTimer = 0;
  /** How Wisps move: through walls, kept on their floor (GDD 17). */
  private wispCollide = wispCollide(this.map);
  // Meetings (GDD 16).
  /** Night time the last meeting ended, or null before the first. */
  private lastMeetingEnd: number | null = null;
  /** The reported body's session id, which disappears after the meeting. */
  private meetingBodyId: string | null = null;
  /** This meeting's votes: voter -> player voted for, or SKIP. */
  private votes = new Map<string, string>();
  /** Who the vote removed, out at the end of the meeting. */
  private removedId: string | null = null;
  /** Players who left during the night, so the end screen still shows their role (GDD 18). */
  private departed: { name: string; role: Role }[] = [];
  /** Tonight's events (GDD 19, PRD 10.6), and everyone who played it. */
  private record = new NightRecord();
  private cast: Cast = new Map();
  /** The finished night's match log, written once we know whether Rematch was pressed. */
  private pendingLog: ((rematch: boolean) => void) | null = null;
  /** Who called this meeting, and how. */
  private meetingCallerId = "";
  /** Held slots of dropped players: rejecting one ends the wait early (tests). */
  private held = new Map<string, { reject: Function }>();

  async onCreate() {
    // The 5-letter room code is the Colyseus room id, so friends join with joinById(code).
    this.roomId = uniqueRoomCode();

    // Voice room names are unique even if a room code is reused after a restart.
    const voice = HauntedRoom.voiceFactory(`${this.roomId}-${Date.now()}`);
    try {
      await voice.start();
      this.voice = voice;
    } catch (err) {
      console.error("Voice could not start; this room runs without voice.", err);
      recordVoiceStart(err);
    }

    await initPhysics();
    this.physics = new PhysicsWorld(this.map);
    this.state.host = "";
    // While the relic door is locked the ghost cannot get past it either (GDD 10).
    const relicDoor = this.map.relicDoor;
    this.openNav = await NavMap.create(this.map);
    this.lockedNav = relicDoor ? await NavMap.create(this.map, [relicDoor]) : this.openNav;
    this.newNight();

    this.onMessage("input", (client, raw: unknown) => {
      const sim = this.sims.get(client.sessionId);
      const input = sanitizeInput(raw);
      if (!sim || !input) return;
      sim.inputs.push(input);
      // A client that floods inputs only loses its oldest ones.
      if (sim.inputs.length > config.net.maxQueuedInputs) sim.inputs.shift();
    });

    this.onMessage("flashlight", (client) => {
      const player = this.state.players.get(client.sessionId);
      // Downed and dead players cannot use items (GDD Section 7).
      if (player && player.health === "alive") player.flashlightOn = !player.flashlightOn;
    });

    this.onMessage("use", (client, msg: unknown) => {
      const down = typeof msg === "object" && msg !== null && (msg as { down?: unknown }).down === true;
      if (down) this.startUse(client.sessionId);
      else this.cancelAction(client.sessionId);
    });

    this.onMessage("pourSalt", (client) => {
      const sim = this.sims.get(client.sessionId);
      const player = this.state.players.get(client.sessionId);
      if (!sim || !player || sim.action || !this.playing) return;
      if (player.health !== "alive" || player.hidingSpot || player.salt <= 0) return;
      this.setAction(sim, player, { kind: "salt", elapsed: 0 });
    });

    this.onMessage("photo", (client) => this.takePhoto(client.sessionId));
    this.onMessage("start", (client) => this.startCountdown(client));
    // The lobby (GDD 5).
    this.onMessage("ready", (client, msg: unknown) => {
      const ready = typeof msg === "object" && msg !== null && (msg as { ready?: unknown }).ready === true;
      this.setReady(client, ready);
    });
    this.onMessage("settings", (client, msg: unknown) => this.hostSettings(client, msg));
    this.onMessage("kick", (client, msg: unknown) => {
      const target = typeof msg === "object" && msg !== null ? (msg as { target?: unknown }).target : undefined;
      if (typeof target === "string") this.kick(client, target);
    });
    this.onMessage("rematch", (client) => this.rematch(client));
    this.onMessage("wispFloor", (client, msg: unknown) => {
      const dir = typeof msg === "object" && msg !== null ? (msg as { dir?: unknown }).dir : undefined;
      if (dir === 1 || dir === -1) this.wispChangeFloor(client.sessionId, dir);
    });
    this.onMessage("ouija", (client, msg: unknown) => {
      const target = typeof msg === "object" && msg !== null ? (msg as { target?: unknown }).target : undefined;
      if (typeof target === "string") this.pushOuija(client.sessionId, target);
    });
    this.onMessage("vote", (client, msg: unknown) => {
      const target = typeof msg === "object" && msg !== null ? (msg as { target?: unknown }).target : undefined;
      if (typeof target === "string") this.castVote(client.sessionId, target);
    });
    this.onMessage("power", (client, msg: unknown) => {
      const m = typeof msg === "object" && msg !== null ? (msg as { kind?: unknown; target?: unknown }) : {};
      if (typeof m.kind === "string" && (POWER_KINDS as readonly string[]).includes(m.kind)) {
        this.usePower(client, m.kind as PowerKind, typeof m.target === "string" ? m.target : undefined);
      }
    });

    this.onMessage("tasksRequest", (client) => this.sendTasks(client.sessionId));
    this.onMessage("taskDone", (client, msg: unknown) => {
      const id = typeof msg === "object" && msg !== null ? (msg as { stationId?: unknown }).stationId : undefined;
      if (typeof id === "string") this.finishTask(client.sessionId, id);
    });
    this.onMessage("taskCancel", (client) => this.closeTask(client.sessionId, "cancelled"));
    this.onMessage("taskLook", (client, msg: unknown) => this.taskLook(client.sessionId, msg));
    this.onMessage("taskNoise", (client) => this.taskNoise(client.sessionId));
    this.onMessage("dropRelic", (client) => this.dropRelic(client.sessionId, true));
    const field = (msg: unknown, name: string): string | null => {
      const v = typeof msg === "object" && msg !== null ? (msg as Record<string, unknown>)[name] : undefined;
      return typeof v === "string" ? v : null;
    };
    this.onMessage("bagRequest", (client) => this.sendBag(client.sessionId));
    this.onMessage("hold", (client, msg: unknown) => {
      const what = field(msg, "what");
      if (what !== null) this.hold(client.sessionId, what);
    });
    this.onMessage("raise", (client, msg: unknown) => {
      const up = typeof msg === "object" && msg !== null && (msg as { up?: unknown }).up === true;
      this.raise(client.sessionId, up);
    });
    this.onMessage("dropItem", (client, msg: unknown) => {
      const id = field(msg, "id");
      if (id !== null) this.dropItem(client.sessionId, id);
    });
    this.onMessage("giveItem", (client, msg: unknown) => {
      const id = field(msg, "id");
      const to = field(msg, "to");
      if (id !== null && to !== null) this.giveItem(client.sessionId, id, to);
    });

    this.onMessage("voiceRequest", (client) => {
      const player = this.state.players.get(client.sessionId);
      if (player) void this.sendVoiceJoin(client, player.name);
    });

    this.onMessage("micCheck", (client) => {
      const sim = this.sims.get(client.sessionId);
      if (sim) sim.micCheck = { samples: [], elapsed: 0 };
    });

    if (DEBUG) {
      this.onMessage("debug", (client, msg: { nightTime?: number; down?: boolean; bleedLeft?: number; huntIn?: number; teleport?: { x: number; z: number }; giveTask?: string; hideRelicAt?: string; toggleGhost?: boolean; possessed?: boolean; startNow?: boolean; developPhotos?: boolean; curse?: boolean; meeting?: boolean; skipStep?: boolean; freezeClock?: boolean; startRitual?: boolean; openBasement?: boolean; mystery?: boolean; spawnItem?: string; refill?: boolean; giveRelic?: boolean; trialTasks?: boolean; errandNeed?: number }) => {
        // A room for trying new tasks (GDD 26.18), chosen before the night. Real rooms never are.
        if (msg?.trialTasks && this.state.stage === "waiting") {
          this.trialTasks = true;
          for (const id of this.sims.keys()) this.sendTasks(id);
        }
        if (typeof msg?.nightTime === "number") this.state.nightTime = msg.nightTime;
        // Stop the night clock (to try things without dawn coming), or start it again.
        if (typeof msg?.freezeClock === "boolean") this.clockFrozen = msg.freezeClock;
        // Skip to the ritual (to try Taint): the basement opens and everyone stands in the circle.
        if (msg?.startRitual && this.state.stage === "night") this.debugStartRitual();
        // A night without the mystery (to try the rest as before), set before the night starts.
        if (msg?.mystery === false && this.state.stage === "waiting") {
          this.settings = { ...this.settings, mystery: false };
          this.ghostSuspect = null;
          this.state.settings = JSON.stringify(this.settings);
        }
        // Skip to the offering (to try the mystery): every relic is placed and the basement opens.
        // Open the basement without the relics (to walk it alone), in the night or walking the hotel before it.
        if (msg?.openBasement && (this.state.stage === "night" || this.state.stage === "waiting")) {
          this.debugOpenBasement();
          const opened: ServerMessages["debugBasement"] = {};
          this.broadcast("debugBasement", opened);
        }
        // How many of an errand's items the tasks given from now on need (to try each case), or rolled again (0).
        if (typeof msg?.errandNeed === "number") this.errandNeed = Math.max(0, Math.floor(msg.errandNeed));
        // Swap your first task for this station's (to try a particular task).
        const mine = this.sims.get(client.sessionId);
        if (mine && typeof msg?.giveTask === "string" && this.map.tasks.some((t) => t.id === msg.giveTask)) {
          // The same one again: whole, and off the bar, or shown over and over it would fill.
          if (mine.tasks[0]?.done && mine.tasks[0].stationId === msg.giveTask) {
            if (mine.role === "investigator") this.state.tasksDone = Math.max(0, this.state.tasksDone - 1);
            this.state.stations.get(msg.giveTask)!.done = false;
          }
          mine.tasks[0] = { stationId: msg.giveTask, done: false };
          // Trying a new task: only that one.
          if (this.trialTasks) mine.tasks.length = 1;
          this.sendTasks(client.sessionId);
          if (this.state.stage === "night") this.spawnErrandItems();
        }
        // Move the first hidden relic to this place to search (to try finding one).
        const at = typeof msg?.hideRelicAt === "string" ? this.searchPlace(msg.hideRelicAt) : null;
        const hidden = this.relics.find((r) => r.status === "hidden");
        if (at && hidden) Object.assign(hidden, { spotId: at.spot.id, placeId: at.place.id, x: at.place.x, z: at.place.z });
        if (typeof msg?.huntIn === "number") this.ghost.debugHuntIn(msg.huntIn);
        // Send the ghost away for everyone in the room, or bring it back (to test in peace).
        if (msg?.toggleGhost) {
          this.ghostPaused = !this.ghostPaused;
          this.ghost.debugPause(this.ghostPaused);
          const paused: ServerMessages["debugGhost"] = { paused: this.ghostPaused };
          this.broadcast("debugGhost", paused);
        }
        // Be possessed whatever the player count (set before the night starts).
        const me = this.sims.get(client.sessionId);
        if (me && msg?.possessed && this.state.stage === "waiting") me.wantsPossessed = true;
        // Skip the countdown and intro: roles are dealt and the night starts now.
        if (msg?.startNow && (this.state.stage === "waiting" || this.state.stage === "countdown")) {
          this.dealRoles();
          this.startNight();
        }
        // Put a fetched item at your feet (until tasks deal them).
        const spawner = this.state.players.get(client.sessionId);
        if (spawner && typeof msg?.spawnItem === "string" && Object.hasOwn(config.items, msg.spawnItem)) this.spawnItem(msg.spawnItem as ItemKind, spawner.x, spawner.z);
        // Salt and shots again, or a relic in your bag (to show them over and over).
        if (spawner && msg?.refill) Object.assign(spawner, { salt: config.salt.carryMax, cameraShots: Math.max(...config.camera.shotOptions) });
        const spare = this.relics.find((r) => r.status !== "carried" && r.status !== "crumbled");
        if (spawner && msg?.giveRelic && !spawner.relic && spare) this.carry(spawner, spare);
        if (msg?.developPhotos) this.developPhotos();
        // Call a meeting whatever the rules say, and skip to the end of a meeting's step.
        if (msg?.meeting && this.playing) this.startMeeting(client.sessionId, null);
        if (msg?.skipStep && this.state.meeting) this.state.meetingLeft = 0;
        // Start your curse glow without using a power (to try the camera).
        if (mine && msg?.curse) mine.curseLeft = config.camera.curseGlowSec;
        if (msg?.down) this.downPlayer(client.sessionId);
        const player = this.state.players.get(client.sessionId);
        if (player && typeof msg?.bleedLeft === "number") player.bleedLeft = msg.bleedLeft;
        // Jump straight to a spot (tests on the full map, where walking would take a minute).
        const sim = this.sims.get(client.sessionId);
        if (player && sim && typeof msg?.teleport?.x === "number" && typeof msg.teleport.z === "number") {
          sim.move = { ...sim.move, x: msg.teleport.x, z: msg.teleport.z };
          player.x = msg.teleport.x;
          player.z = msg.teleport.z;
        }
      });
    }

    this.setSimulationInterval((deltaMs) => this.tick(deltaMs / 1000), 1000 / config.net.tickRate);
  }

  onJoin(client: Client, options?: JoinOptions) {
    const problem = versionProblem(options?.protocol);
    if (problem) throw new Error(problem);
    const name = cleanPlayerName(options?.name);
    if (!name) throw new Error(`Name must be 1 to ${config.room.nameMaxLength} characters`);
    // Nobody can join after the countdown starts (GDD 5).
    if (this.state.stage !== "waiting") throw new Error("This night has already started");

    const spawn = this.nextSpawn();
    const body = this.physics.addBody();
    const tasks = this.dealTasks();
    this.sims.set(client.sessionId, {
      ...this.freshSim(spawn),
      tasks,
      collide: body.collide,
      removeBody: body.remove,
      normalDbfs: null,
      voiceLevel: "silent",
      recentLevels: [],
      voiceNoiseM: 0,
      micDeadSec: 0,
      micLost: false,
      micCheck: null,
      wantsPossessed: false,
    });

    this.state.players.set(client.sessionId, new Player({ name, lastSeq: 0, character: "", ready: false, connected: true, ...this.freshPlayer(spawn) }));
    this.state.tasksTotal += this.sims.get(client.sessionId)!.tasks.length;
    if (!this.state.host) this.state.host = client.sessionId;
    this.announce("join", name, `${name} joined the room`);
    // The voice pass is sent when the client asks ("voiceRequest"), not here: a message sent
    // during the join can reach the client before it has started listening, and be lost.
  }

  /** Gives the player their voice pass, or tells them voice is off on this server. */
  private async sendVoiceJoin(client: Client, name: string) {
    let msg: ServerMessages["voice"] = { disabled: true };
    try {
      msg = (await this.voice.join(client.sessionId, name)) ?? { disabled: true };
      if (this.voice.enabled) recordVoiceStart();
    } catch (err) {
      console.error("Voice could not start for this player; they play without voice.", err);
      recordVoiceStart(err);
    }
    // Debug servers only: no microphone needed, so one person can test with several tabs.
    if (DEBUG && "url" in msg) msg = { ...msg, micOptional: true };
    client.send("voice", msg);
  }

  /**
   * A connection was lost without leaving (GDD 18): the character freezes where it stands, and
   * the ghost can still hit it. The slot is held for disconnect.holdSec; onLeave runs if they never return.
   */
  onDrop(client: Client) {
    const player = this.state.players.get(client.sessionId);
    const sim = this.sims.get(client.sessionId);
    if (!player || !sim) return;
    player.connected = false;
    sim.inputs = [];
    if (sim.task) this.closeTask(client.sessionId, "cancelled");
    if (sim.action) this.cancelAction(client.sessionId);
    if (player.ready && (this.state.stage === "waiting" || this.state.stage === "countdown")) {
      player.ready = false;
      if (this.state.stage === "countdown") this.cancelCountdown(`${player.name} lost their connection.`);
    }
    // Host rights pass to whoever has been connected longest (GDD 18).
    if (this.state.host === client.sessionId) {
      const next = [...this.state.players.entries()].find(([id, p]) => id !== client.sessionId && p.connected);
      if (next) this.state.host = next[0];
    }
    this.announce("lobby", player.name, `${player.name} lost their connection. Waiting ${config.disconnect.holdSec} s for them.`);
    try {
      this.held.set(client.sessionId, this.allowReconnection(client, config.disconnect.holdSec));
    } catch {
      // The room is closing (server shutdown): nobody is coming back.
    }
  }

  /** They came back in time: same role, tasks and items. Their private messages are sent again. */
  onReconnect(client: Client) {
    this.held.delete(client.sessionId);
    const player = this.state.players.get(client.sessionId);
    if (!player) return;
    player.connected = true;
    if (!this.state.host) this.state.host = client.sessionId;
    if (this.state.stage === "intro" || this.state.stage === "night") this.sendRole(client);
    this.sendTasks(client.sessionId);
    this.sendBag(client.sessionId);
    this.announce("lobby", player.name, `${player.name} is back.`);
  }

  onLeave(client: Client) {
    this.held.delete(client.sessionId);
    const leaving = this.sims.get(client.sessionId);
    // A player who leaves takes their unfinished tasks off the bar; finished ones still count.
    // (The possessed's fake tasks left the bar when roles were dealt.)
    if (leaving && leaving.role === "investigator") this.state.tasksTotal -= leaving.tasks.filter((t) => !t.done).length;
    // Gone for good during the night: the end screen still shows their role (GDD 18).
    const name = this.state.players.get(client.sessionId)?.name;
    if (leaving && name && (this.state.stage === "intro" || this.state.stage === "night") && !this.state.winner) {
      this.departed.push({ name, role: leaving.role });
    }
    // A relic they carried falls where they stood (GDD 18).
    this.dropRelic(client.sessionId, false);
    this.returnItems(client.sessionId);
    leaving?.removeBody();
    this.sims.delete(client.sessionId);
    this.votes.delete(client.sessionId);
    if (this.removedId === client.sessionId) this.removedId = null;
    this.seesGhost.delete(client.sessionId);
    this.voice.remove(client.sessionId);
    const player = this.state.players.get(client.sessionId);
    if (!player) return;
    this.state.players.delete(client.sessionId);
    if (this.state.stage === "countdown") this.cancelCountdown(`${player.name} left.`);
    // The host's rights pass to whoever has waited longest (GDD 5).
    if (this.state.host === client.sessionId) this.state.host = this.state.players.keys().next().value ?? "";
    this.announce("leave", player.name, `${player.name} left the room`);
  }

  async onDispose() {
    this.flushLog(false);
    activeCodes.delete(this.roomId);
    await this.voice.dispose();
  }

  private tick(elapsedSec: number) {
    this.voiceTimer += elapsedSec;
    if (this.voiceTimer * 1000 >= config.voice.subscriptionRefreshMs) {
      this.tickVoice(this.voiceTimer);
      this.voiceTimer = 0;
    }
    // The match is over: everything stops but voice, so everyone can talk it over.
    if (this.state.winner) return;
    this.tickStage(elapsedSec);

    for (const [sessionId, sim] of this.sims) {
      const player = this.state.players.get(sessionId);
      if (player) this.tickPlayer(sim, player, elapsedSec);
      if (player) this.checkHeld(sessionId, sim, player);
    }

    if (this.nightStarted && this.state.meeting) {
      // The clock, the ghost, the ritual and every cooldown wait for the meeting (GDD 16.2).
      this.tickMeeting(elapsedSec);
    } else if (this.nightStarted) {
      this.tickPowers(elapsedSec);
      this.tickRitual(elapsedSec);
      if (this.clockFrozen) this.backdateClockTimers(elapsedSec);
      else this.state.nightTime = Math.min(this.state.nightTime + elapsedSec, this.state.nightLength);
      let part = nightPart(this.state.nightTime, this.state.nightLength);
      // With every possessed player gone, the ghost turns Furious for the rest of the night (GDD 18).
      if (part !== "dawn" && this.possessedGone()) part = "furious";
      if (part === "dawn" && this.overtimeHolds()) {
        // Overtime: the night waits while the ritual can still finish (GDD 4). The ghost stays furious.
        this.overtimeUsed += elapsedSec;
        this.state.overtime = true;
        part = "furious";
      } else {
        this.state.overtime = false;
      }
      this.state.part = this.state.overtime ? "overtime" : part;
      if (!this.ghostPaused) this.ghost.update(elapsedSec, part, this.state.players.size);
      this.trick?.update(elapsedSec);
      this.checkResult(part === "dawn");
    }
    this.noises.length = 0;
    this.sendGhostPositions();
    this.relicTimer += elapsedSec;
    this.returnLost(elapsedSec);
    if (this.relicTimer >= 1 / config.relics.nearUpdateHz) {
      this.relicTimer = 0;
      this.sendRelicsNear();
      this.sendItemsNear();
      if (this.trialTasks) this.sendTaskLooks();
    }
  }

  // ---------- A fresh night (Phase 7: rematch and lobby settings) ----------

  /**
   * Sets up a whole new night from the room's settings: when the room is made, when the host
   * changes a setting in the lobby, and on a rematch. The players, their mic checks and how often
   * each was possessed stay (GDD 19). Characters go back in the deck: each night deals new ones.
   */
  private newNight() {
    const s = this.settings;
    this.nightStarted = false;
    this.overtimeUsed = 0;
    this.noises.length = 0;
    // Everyone stops seeing last night's ghost.
    if (this.seesGhost.size > 0) this.broadcast("ghost", null);
    this.seesGhost.clear();
    this.saltCounter = 0;
    this.photos = [];
    this.relics = [];
    this.items = [];
    this.taskLooks.clear();
    this.relicTimer = 0;
    this.noInvestigators = false;
    this.possessedDealt = false;
    this.blackoutUsed = false;
    this.blackoutLeft = 0;
    this.taintsUsed = 0;
    this.lastTaintAt = -Infinity;
    this.doorLocks.clear();
    this.powerStatusTimer = 0;
    this.lastMeetingEnd = null;
    this.meetingBodyId = null;
    this.votes.clear();
    this.removedId = null;
    this.departed = [];
    this.record = new NightRecord();
    this.cast = new Map();
    this.spawnIndex = 0;
    for (const player of this.state.players.values()) player.character = "";

    for (const door of this.map.doors) {
      const state = this.state.doors.get(door.id);
      if (!state) this.state.doors.set(door.id, new Door({ open: false, locked: false }));
      else {
        this.setDoor(door.id, false);
        state.locked = false;
      }
    }
    this.state.saltLines.clear();
    this.state.saltJars.clear();
    this.state.stations.clear();
    this.state.searchPlaces.clear();
    this.state.relics.clear();
    this.state.blackout = false;
    this.state.taintLeft = 0;
    this.state.ghostNamed = "";
    this.state.altarWait = 0;
    this.state.meeting = "" satisfies MeetingStep;
    this.state.meetingLeft = 0;
    this.state.meetingCaller = "";
    this.state.meetingBody = "";
    // Every jar spot is stocked whatever the player count.
    for (const jar of this.map.saltJars) this.state.saltJars.set(jar.id, new SaltJar({ taken: false }));
    for (const station of this.map.tasks) this.state.stations.set(station.id, new TaskStation({ done: false, clue: "" }));
    // Tonight's ghost, and the relics: its own belonging is always one of them (GDD 26.13).
    const mystery = s.mystery ? pickMystery(this.map, s.relics) : null;
    this.ghostSuspect = mystery?.ghost ?? null;
    const relicNames = mystery?.relicNames ?? this.map.relicNames;
    // Relics hide in random spots each match (GDD 10).
    for (const spot of this.map.relicSpots) {
      for (const place of spot.places ?? []) this.state.searchPlaces.set(place.id, new SearchPlace({ searched: false }));
    }
    pickRelicSpots(this.map.relicSpots, s.relics, config.relics.minSpacingM, Math.random, (a, b) => this.hearingDistance(a, b)).forEach((spot, i) => {
      const id = `R${i + 1}`;
      // In a group, the relic hides in one of its places, picked at random (GDD 26.5).
      const places = searchPlaces(spot);
      const place = places[Math.floor(Math.random() * places.length)]!;
      this.relics.push({ id, spotId: spot.id, placeId: place.id, x: place.x, z: place.z, status: "hidden" });
      this.state.relics.set(id, new Relic({ name: relicNames[i] ?? `Relic ${i + 1}`, status: "hidden", carrier: "" }));
    });
    this.state.stage = "waiting" satisfies Stage;
    this.state.stageLeft = 0;
    this.state.tasksDone = 0;
    this.state.tasksTotal = 0;
    this.state.nightLength = s.lengthMin * 60;
    this.state.nightTime = 0;
    this.state.part = "quiet";
    this.state.overtime = false;
    this.state.ritualReady = false;
    this.state.ritualStarted = false;
    this.state.ritualProgress = 0;
    this.state.circleCount = 0;
    this.state.winner = "";
    this.state.endReason = "";
    this.state.settings = JSON.stringify(s);
    this.state.settingsCode = settingsCode(s);

    // The ghost starts asleep where the map says (far from the spawn), else in the last room listed.
    const lastRoom = this.map.rooms[this.map.rooms.length - 1]!;
    const start = this.map.ghostStart ?? { x: (lastRoom.minX + lastRoom.maxX) / 2, z: (lastRoom.minZ + lastRoom.maxZ) / 2 };
    this.ghost = new Ghost(this.lockedNav, this.ghostWorld(), start, s.difficulty);
    if (this.ghostPaused) this.ghost.debugPause(true);
    this.trick = createTrick(this.map.ghostTrick, {
      ghost: () => this.ghost,
      // The relic door opens only by its relics.
      doors: this.map.doors.filter((d) => d.id !== this.map.relicDoor),
      isDoorOpen: (id) => this.state.doors.get(id)?.open ?? true,
      swingDoor: (id) => this.setDoor(id, true),
      ring: (at) => {
        // The bell is in the middle of the room the ghost is in, so it tells the room, not the spot.
        const room = nearestRoom(this.map, at.x, at.z);
        const msg: ServerMessages["bellRing"] = { x: (room.minX + room.maxX) / 2, z: (room.minZ + room.maxZ) / 2 };
        this.broadcast("bellRing", msg);
      },
      distance: (a, b) => this.hearingDistance(a, b),
      random: Math.random,
    });

    // Everyone back at the spawn, with fresh tasks and items.
    for (const sim of this.sims.values()) sim.tasks = [];
    for (const [id, sim] of this.sims) {
      const player = this.state.players.get(id);
      if (!player) continue;
      const spawn = this.nextSpawn();
      Object.assign(sim, this.freshSim(spawn));
      Object.assign(player, this.freshPlayer(spawn));
      sim.tasks = this.dealTasks();
      this.state.tasksTotal += sim.tasks.length;
      this.sendTasks(id);
      this.sendBag(id);
    }
  }

  private nextSpawn() {
    return this.map.spawns[this.spawnIndex++ % this.map.spawns.length]!;
  }

  /** A task list for one more player, avoiding tasks others hold (GDD 26.5). */
  private dealTasks(): PlayerSim["tasks"] {
    return assignTasks(this.map.tasks.filter((t) => !t.trial?.only), this.settings.tasksPerPlayer, Math.random, takenTasks([...this.sims.values()].map((s) => s.tasks))).map((t) => ({
      stationId: t.id,
      done: false,
    }));
  }

  /** A player's server-only data at the start of a night. Mic and voice data are kept. */
  private freshSim(spawn: { x: number; z: number }) {
    return {
      move: initialMoveState(spawn.x, spawn.z),
      inputs: [] as MoveInput[],
      budget: 0,
      noiseM: 0,
      immuneLeft: 0,
      action: null,
      breathLeft: 0,
      flashlightBeforeDowned: true,
      task: null,
      role: "investigator" as Role,
      cooldowns: { slamDoor: 0, summon: 0, blackout: 0, taint: 0, alterClue: 0 },
      curseLeft: 0,
      hitAt: -Infinity,
      trappedAt: -Infinity,
      beforeMeeting: null,
      ouijaPushed: false,
      cluesAltered: 0,
      held: "",
      raised: false,
    } satisfies Partial<PlayerSim>;
  }

  /** A player's shared state at the start of a night (their name and Ready stay). */
  private freshPlayer(spawn: { x: number; z: number }) {
    const move = initialMoveState(spawn.x, spawn.z);
    return {
      x: move.x,
      z: move.z,
      yaw: 0,
      pitch: 0,
      crouching: false,
      flashlightOn: true,
      stamina: move.stamina,
      regenWait: 0,
      health: "alive" satisfies Health,
      bleedLeft: 0,
      hidingSpot: "",
      holdingBreath: false,
      breathCooldown: 0,
      action: "",
      actionProgress: 0,
      salt: this.settings.saltPerPlayer,
      cameraShots: this.settings.cameraShots,
      relic: "",
      voted: false,
      bodyGone: false,
      bellUses: this.settings.bellUses,
      bodyX: 0,
      bodyZ: 0,
      holding: "",
    };
  }

  // ---------- The lobby (GDD 5) ----------

  private refuseLobby(client: Client, reason: string) {
    client.send("lobbyRefused", { reason } satisfies ServerMessages["lobbyRefused"]);
  }

  /** The mic check is needed before Ready, unless voice is off on this server or it is a debug server (FR-L4). */
  private needsMicCheck(sim: PlayerSim): boolean {
    return this.voice.enabled && !DEBUG && sim.normalDbfs === null;
  }

  private setReady(client: Client, ready: boolean) {
    const player = this.state.players.get(client.sessionId);
    const sim = this.sims.get(client.sessionId);
    const lobby = this.state.stage === "waiting" || this.state.stage === "countdown";
    if (!player || !sim || !lobby || player.ready === ready) return;
    if (ready && this.needsMicCheck(sim)) return this.refuseLobby(client, "Do the mic check first: the ghost hears your real voice.");
    player.ready = ready;
    if (!ready && this.state.stage === "countdown") this.cancelCountdown(`${player.name} is not Ready.`);
  }

  /** The host picks a preset or changes settings; everyone sees it at once (FR-L5). Locked from the countdown. */
  private hostSettings(client: Client, msg: unknown) {
    if (client.sessionId !== this.state.host) return;
    if (this.state.stage !== "waiting") return this.refuseLobby(client, "Settings are locked once the countdown starts.");
    const m = (typeof msg === "object" && msg !== null ? msg : {}) as { preset?: unknown; change?: unknown };
    let next: MatchSettings | null = null;
    if (m.preset === "standard" || m.preset === "beginner" || m.preset === "hardcore") next = presetSettings(m.preset, this.settings.map);
    else if (m.change !== undefined) next = changeSettings(this.settings, m.change, [this.map.id]);
    if (!next) return this.refuseLobby(client, "That setting is not allowed.");
    this.settings = next;
    this.newNight();
    const host = this.state.players.get(client.sessionId)?.name ?? "";
    this.announce("lobby", host, `Settings changed: ${this.state.settingsCode}`);
  }

  private kick(client: Client, target: string) {
    if (client.sessionId !== this.state.host || target === client.sessionId) return;
    if (this.state.stage !== "waiting") return this.refuseLobby(client, "Players can be removed only in the lobby.");
    const victim = this.clients.getById(target);
    if (!victim) return;
    victim.send("kicked", { reason: "The host removed you from the room." } satisfies ServerMessages["kicked"]);
    // A kick is a leave, not a lost connection: no slot is held.
    victim.leave(4000);
  }

  /** The host takes everyone back to the lobby for another night with the same settings (GDD 19). */
  private rematch(client: Client) {
    if (client.sessionId !== this.state.host || !this.state.winner) return;
    this.flushLog(true);
    this.newNight();
    for (const player of this.state.players.values()) player.ready = false;
  }

  private cancelCountdown(why: string) {
    this.state.stage = "waiting" satisfies Stage;
    this.state.stageLeft = 0;
    this.announce("lobby", "", `Countdown stopped: ${why}`);
  }

  // ---------- Starting the night (GDD 4.1 and 5) ----------

  private startCountdown(client: Client) {
    if (client.sessionId !== this.state.host || this.state.stage !== "waiting") return;
    const refuse = (reason: string) => client.send("startRefused", { reason } satisfies ServerMessages["startRefused"]);
    // Debug servers may start with fewer players, to test alone.
    if (this.state.players.size < config.players.min && !DEBUG) return refuse(`At least ${config.players.min} players are needed to start.`);
    // The host's own Start counts as their Ready (GDD 26.14); they still need the mic check.
    const hostSim = this.sims.get(client.sessionId);
    if (hostSim && this.needsMicCheck(hostSim)) return refuse("Do the mic check first: the ghost hears your real voice.");
    const waiting = [...this.state.players.entries()].filter(([id, p]) => id !== client.sessionId && !p.ready).map(([, p]) => p.name);
    if (waiting.length > 0) return refuse(`Waiting for ${waiting.join(", ")} to be Ready.`);
    this.state.stage = "countdown" satisfies Stage;
    this.state.stageLeft = config.match.countdownSec;
  }

  /** The countdown, then roles and the intro, then the night. */
  private tickStage(dt: number) {
    if (this.state.stage !== "countdown" && this.state.stage !== "intro") return;
    this.state.stageLeft = Math.max(0, this.state.stageLeft - dt);
    if (this.state.stageLeft > 0) return;
    if (this.state.stage === "countdown") {
      this.dealRoles();
      this.state.stage = "intro" satisfies Stage;
      this.state.stageLeft = config.match.introSec;
    } else {
      this.startNight();
    }
  }

  /** Deals everyone a character (GDD 26.14), picks the possessed (GDD 3, 19) and tells each player their role, privately. */
  private dealRoles() {
    const ids = [...this.sims.keys()];
    for (const [id, character] of dealCharacters(ids, Math.random)) {
      const player = this.state.players.get(id);
      if (player) player.character = character;
    }
    const forced = ids.filter((id) => this.sims.get(id)!.wantsPossessed);
    const count = Math.max(0, possessedCount(ids.length, this.settings.possessed) - forced.length);
    const picked = [...forced, ...pickPossessed(ids.filter((id) => !forced.includes(id)), this.timesPossessed, count)];
    for (const id of picked) {
      const sim = this.sims.get(id)!;
      sim.role = "possessed";
      this.timesPossessed.set(id, (this.timesPossessed.get(id) ?? 0) + 1);
      // The possessed's tasks are fake: they leave the team bar (GDD 9).
      this.state.tasksTotal -= sim.tasks.filter((t) => !t.done).length;
    }
    this.noInvestigators = picked.length === ids.length;
    this.possessedDealt = picked.length > 0;
    this.dealClues();
    for (const client of this.clients) this.sendRole(client);
    for (const [id, sim] of this.sims) this.cast.set(id, { name: this.state.players.get(id)?.name ?? "", role: sim.role });
  }

  private flushLog(rematch: boolean) {
    this.pendingLog?.(rematch);
    this.pendingLog = null;
  }

  /** A player's session id from their state. */
  private idOf(player: Player): string {
    for (const [id, p] of this.state.players) if (p === player) return id;
    return "";
  }

  /** Your role, privately (PRD 10.3): when roles are dealt, and again after a reconnect. */
  private sendRole(client: Client) {
    const sim = this.sims.get(client.sessionId);
    if (!sim) return;
    const partners =
      sim.role === "possessed" && this.settings.knowEachOther
        ? [...this.sims].filter(([id, s]) => id !== client.sessionId && s.role === "possessed").map(([id]) => this.state.players.get(id)?.name ?? "")
        : [];
    const msg: ServerMessages["role"] = { role: sim.role, partners };
    if (sim.role === "possessed" && this.ghostSuspect) msg.ghost = this.ghostSuspect.name;
    client.send("role", msg);
  }

  /** Every clue task goes to an investigator, never the possessed (GDD 26.13). */
  private dealClues() {
    if (!this.ghostSuspect) return;
    const dealt = [...this.sims].map(([id, sim]) => ({ id, investigator: sim.role === "investigator", tasks: sim.tasks }));
    const changed = dealClueTasks(dealt, this.map.tasks, clueStations(this.map).map((s) => s.id));
    for (const p of dealt) {
      if (!changed.has(p)) continue;
      // The possessed's list may shrink; their tasks are already off the bar.
      this.sims.get(p.id)!.tasks = p.tasks;
      this.sendTasks(p.id);
    }
  }

  private startNight() {
    this.state.stage = "night" satisfies Stage;
    this.state.stageLeft = 0;
    this.nightStarted = true;
    this.spawnErrandItems();
  }

  /** Tasks, relics, items and hiding wait for the night; before it you can only walk about and use doors. */
  private get playing(): boolean {
    return this.state.stage === "night" && !this.state.winner && !this.state.meeting;
  }

  // ---------- The possessed's powers (GDD 14) ----------

  private usePower(client: Client, kind: PowerKind, target: string | undefined) {
    const sim = this.sims.get(client.sessionId);
    const player = this.state.players.get(client.sessionId);
    if (!sim || !player || sim.role !== "possessed") return;
    const refuse = (reason: string) => {
      const msg: ServerMessages["powerRefused"] = { kind, reason };
      client.send("powerRefused", msg);
    };
    // No powers before the night, while downed, or in Quiet (GDD 14.3). Meetings will stop them too.
    if (!this.playing || player.health !== "alive") return refuse("Not now.");
    const status = this.powerStatus(sim, kind);
    if (status.state === "locked") return refuse(kind === "taint" ? "Only during the ritual." : "Not yet.");
    if (status.state === "used") return refuse("Already used.");
    if (status.state === "cooldown") return refuse(`Ready in ${Math.ceil(status.cooldownLeft)} s.`);
    const result =
      kind === "slamDoor"
        ? this.slamDoor(sim, target)
        : kind === "summon"
          ? this.summon(client.sessionId, sim, target)
          : kind === "blackout"
            ? this.startBlackout()
            : kind === "alterClue"
              ? this.alterClue(sim)
              : this.taint(sim);
    if (result) return refuse(result);
    const near = [...this.state.players].some(
      ([id, p]) => p.health === "alive" && this.sims.get(id)?.role === "investigator" && this.hearingDistance(p, player) <= config.matchLog.nearInvestigatorM,
    );
    this.record.add({ t: this.state.nightTime, kind: "power", power: kind, by: client.sessionId, investigatorNear: near });
    sim.cooldowns[kind] = powerCooldownSec(kind, this.settings.cooldownSpeed);
    // Every power leaves the curse glow (GDD 14.2, 15.2).
    sim.curseLeft = config.camera.curseGlowSec;
    this.sendPowerStatus();
  }

  private powerStatus(sim: PlayerSim, kind: PowerKind): PowerStatus {
    const clock = { nightTime: this.state.nightTime, nightLength: this.state.nightLength, ritualStarted: this.state.ritualStarted };
    const cooldownLeft = sim.cooldowns[kind];
    let state: PowerStatus["state"] = cooldownLeft > 0 ? "cooldown" : "ready";
    // Blackout off in the lobby settings counts as already used (GDD 20.3).
    if (kind === "blackout" && (this.blackoutUsed || !this.settings.blackout)) state = "used";
    else if (kind === "alterClue" && sim.cluesAltered >= config.powers.alterClue.usesPerMatch) state = "used";
    else if (kind === "taint" && this.taintsUsed >= config.taint.maxPerMatch) state = "used";
    else if (!powerUnlocked(kind, clock)) state = "locked";
    // The team waits taint.cooldownSec between Taints, whoever used the last one (GDD 11).
    const teamWait = kind === "taint" ? this.lastTaintAt + config.taint.cooldownSec - this.state.nightTime : 0;
    if (state === "ready" && teamWait > 0) return { kind, state: "cooldown", cooldownLeft: teamWait };
    return { kind, state, cooldownLeft };
  }

  /** Slam Door: the door slams and locks (GDD 14.2). Returns why it failed, or null. */
  private slamDoor(sim: PlayerSim, doorId: string | undefined): string | null {
    const c = config.powers.slamDoor;
    const def = this.map.doors.find((d) => d.id === doorId);
    if (!def || def.id === this.map.relicDoor) return "No door there.";
    if (this.hearingDistance(sim.move, def) > c.rangeM) return `Too far from the door (${c.rangeM} m at most).`;
    const door = this.state.doors.get(def.id)!;
    if (door.locked) return "That door is already locked.";
    // Players close to the door are the ones it traps; nobody is trapped twice in sameVictimSec (GDD 14.3).
    const trapped: PlayerSim[] = [];
    this.state.players.forEach((p, id) => {
      const other = this.sims.get(id);
      if (other && other !== sim && p.health === "alive" && this.hearingDistance(p, def) <= c.rangeM) trapped.push(other);
    });
    if (trapped.some((t) => this.state.nightTime - t.trappedAt < c.sameVictimSec)) return "Someone there was trapped too recently.";
    for (const t of trapped) t.trappedAt = this.state.nightTime;
    this.setDoor(def.id, false);
    door.locked = true;
    this.doorLocks.set(def.id, c.lockSec);
    // Loud: the ghost hears it from far away (GDD 14.2).
    this.noises.push({ x: def.x, z: def.z, radiusM: c.ghostHearM });
    const msg: ServerMessages["doorSlam"] = { x: def.x, z: def.z };
    this.broadcast("doorSlam", msg);
    return null;
  }

  private unlockDoor(id: string, open: boolean) {
    const door = this.state.doors.get(id);
    if (!door?.locked) return;
    door.locked = false;
    this.doorLocks.delete(id);
    if (open) this.setDoor(id, true);
  }

  /** How many players are pushing on this door right now. */
  private pushers(doorId: string): number {
    let n = 0;
    for (const sim of this.sims.values()) if (sim.action?.kind === "breakDoor" && sim.action.doorId === doorId) n++;
    return n;
  }

  /** Summon: the ghost appears near a player you can see and hunts them (GDD 14.2). */
  private summon(sessionId: string, sim: PlayerSim, targetId: string | undefined): string | null {
    const c = config.powers.summon;
    const victim = targetId ? this.state.players.get(targetId) : undefined;
    const victimSim = targetId ? this.sims.get(targetId) : undefined;
    if (!victim || !victimSim || targetId === sessionId || victim.health !== "alive" || victim.hidingSpot) return "Look at a player first.";
    const me = { x: sim.move.x, z: sim.move.z };
    if (this.hearingDistance(me, victim) > c.targetRangeM) return `Too far (${c.targetRangeM} m at most).`;
    if (!this.physics.lineOfSight(me, victim, SUMMON_SIGHT_HEIGHT_M)) return "You must see them.";
    if (this.state.nightTime - victimSim.hitAt < c.protectAfterHitSec) return "They were hit too recently.";
    if (!this.ghost.summonable) return "The ghost does not answer right now.";
    if (!this.ghost.summon({ id: targetId!, x: victim.x, z: victim.z }, summonSpots(victim))) return "The ghost cannot reach them.";
    // The clues: a whisper near you, and your eyes glow in anyone's light (GDD 14.2).
    const whisper: ServerMessages["powerWhisper"] = { x: me.x, z: me.z };
    const glow: ServerMessages["eyeGlow"] = { id: sessionId };
    const halfCone = (config.flashlight.coneHalfAngleDeg * Math.PI) / 180;
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (!p) continue;
      if (this.hearingDistance(p, me) <= c.whisperM) client.send("powerWhisper", whisper);
      if (client.sessionId === sessionId || !p.flashlightOn || p.health !== "alive") continue;
      const d = this.hearingDistance(p, me);
      // Facing yaw looks along (-sin, -cos).
      const toMe = Math.atan2(-(me.x - p.x), -(me.z - p.z));
      const off = Math.abs(normalizeAngle(toMe - p.yaw));
      if (d <= config.flashlight.coneM && off <= halfCone && this.physics.lineOfSight(p, me, SUMMON_SIGHT_HEIGHT_M)) client.send("eyeGlow", glow);
    }
    return null;
  }

  /** Blackout: every light on the map goes out (GDD 14.2). */
  private startBlackout(): string | null {
    this.blackoutUsed = true;
    this.blackoutLeft = config.powers.blackout.autoRestoreSec;
    this.state.blackout = true;
    return null;
  }

  private endBlackout() {
    this.state.blackout = false;
    this.blackoutLeft = 0;
  }

  /** Taint: black flames on the altar (GDD 11). */
  private taint(sim: PlayerSim): string | null {
    const altar = this.map.altar;
    if (!altar || this.hearingDistance(sim.move, altar) > config.ritual.circleRadiusM) return "Stand in the circle.";
    if (this.state.ritualProgress < config.taint.minProgressPct) return `Only once the ritual is ${config.taint.minProgressPct}% done.`;
    if (this.state.taintLeft > 0) return "The flames already burn.";
    this.taintsUsed += 1;
    this.lastTaintAt = this.state.nightTime;
    this.state.taintLeft = config.taint.windowSec;
    return null;
  }

  /**
   * Alter a clue (GDD 26.13): the nearest clue that is showing changes to point at another
   * suspect. Anyone who saw it before will now disagree with anyone who sees it after.
   */
  private alterClue(sim: PlayerSim): string | null {
    if (!this.ghostSuspect) return "There are no clues here.";
    let found: TaskStation | undefined;
    let best: number = config.powers.alterClue.rangeM;
    for (const def of this.map.tasks) {
      const station = this.state.stations.get(def.id);
      const d = this.hearingDistance(sim.move, def);
      if (station?.clue && d <= best) {
        best = d;
        found = station;
      }
    }
    if (!found) return "Stand by a clue that is showing.";
    found.clue = otherSuspect(this.map, found.clue);
    sim.cluesAltered += 1;
    return null;
  }

  /** Cooldowns, curse glow, locked doors, the blackout and the flames, each tick of the night. */
  private tickPowers(dt: number) {
    this.state.altarWait = Math.max(0, this.state.altarWait - dt);
    for (const sim of this.sims.values()) {
      for (const kind of POWER_KINDS) sim.cooldowns[kind] = Math.max(0, sim.cooldowns[kind] - dt);
      sim.curseLeft = Math.max(0, sim.curseLeft - dt);
    }
    for (const [id, left] of this.doorLocks) {
      if (left - dt <= 0) this.unlockDoor(id, false);
      else this.doorLocks.set(id, left - dt);
    }
    if (this.state.blackout) {
      this.blackoutLeft -= dt;
      if (this.blackoutLeft <= 0) this.endBlackout();
    }
    if (this.state.taintLeft > 0) {
      this.state.taintLeft = Math.max(0, this.state.taintLeft - dt);
      // Not put out in time: the ritual loses half its progress (GDD 11).
      if (this.state.taintLeft === 0) this.state.ritualProgress *= config.taint.progressMultiplier;
    }
    this.powerStatusTimer += dt;
    if (this.powerStatusTimer >= config.powers.statusEverySec) this.sendPowerStatus();
  }

  /** Each possessed player's cooldowns and curse glow, to them only (PRD 10.3). */
  private sendPowerStatus() {
    this.powerStatusTimer = 0;
    for (const client of this.clients) {
      const sim = this.sims.get(client.sessionId);
      if (sim?.role !== "possessed") continue;
      const msg: ServerMessages["powers"] = { list: POWER_KINDS.map((k) => this.powerStatus(sim, k)), curseLeft: sim.curseLeft };
      client.send("powers", msg);
    }
  }

  // ---------- Meetings (GDD 16) ----------

  /** A dead body within reach that is still there, nearest first. */
  private bodyNear(sessionId: string, here: { x: number; z: number }): string | null {
    let best: { id: string; d: number } | null = null;
    this.state.players.forEach((p, id) => {
      if (id === sessionId || p.health !== "dead" || p.bodyGone) return;
      const d = this.hearingDistance(here, { x: p.bodyX, z: p.bodyZ });
      if (d <= config.meetings.reportRangeM && (!best || d < best.d)) best = { id, d };
    });
    return (best as { id: string } | null)?.id ?? null;
  }

  /** Tells this player why no meeting can start now; returns true if it cannot. */
  private refuseMeeting(sessionId: string): boolean {
    const reason = meetingBlocked({
      nightTime: this.state.nightTime,
      hunting: this.ghost.huntingOrAbout,
      overtime: this.state.overtime,
      lastMeetingEnd: this.lastMeetingEnd,
    });
    if (!reason) return false;
    const msg: ServerMessages["meetingRefused"] = { reason };
    this.clients.find((c) => c.sessionId === sessionId)?.send("meetingRefused", msg);
    return true;
  }

  /** Everyone living is pulled to the table (the map's spawns, around it) and the night waits (GDD 16.2). */
  private startMeeting(callerId: string, bodyId: string | null) {
    const s = this.state;
    s.meeting = "evidence" satisfies MeetingStep;
    s.meetingLeft = meetingStepSec("evidence", this.settings);
    s.meetingCaller = s.players.get(callerId)?.name ?? "";
    s.meetingBody = bodyId ? (s.players.get(bodyId)?.name ?? "") : "";
    this.meetingBodyId = bodyId;
    this.meetingCallerId = callerId;
    this.votes.clear();
    this.removedId = null;
    let seat = 0;
    for (const [id, sim] of this.sims) {
      const p = s.players.get(id);
      if (!p) continue;
      this.closeTask(id, "cancelled");
      this.clearAction(sim, p);
      p.voted = false;
      sim.ouijaPushed = false;
      if (p.health === "dead") continue;
      sim.beforeMeeting = { x: sim.move.x, z: sim.move.z, hidingSpot: p.hidingSpot };
      p.hidingSpot = "";
      p.holdingBreath = false;
      const at = this.map.spawns[seat++ % this.map.spawns.length]!;
      this.placePlayer(sim, p, at);
    }
    // New photos are shown as the meeting starts (GDD 15.2).
    this.developPhotos();
  }

  private placePlayer(sim: PlayerSim, player: Player, at: { x: number; z: number }) {
    sim.move = { ...sim.move, x: at.x, z: at.z };
    player.x = at.x;
    player.z = at.z;
  }

  private tickMeeting(dt: number) {
    const s = this.state;
    s.meetingLeft = Math.max(0, s.meetingLeft - dt);
    // Everyone has voted: no need to wait out the clock.
    if (s.meeting === "vote" && this.allVoted()) s.meetingLeft = 0;
    if (s.meetingLeft > 0) return;
    if (s.meeting === "vote") this.showVoteResult();
    const next = nextMeetingStep(s.meeting as MeetingStep);
    if (!next) return this.endMeeting();
    s.meeting = next;
    s.meetingLeft = meetingStepSec(next, this.settings);
  }

  private castVote(sessionId: string, target: string) {
    const voter = this.state.players.get(sessionId);
    if (this.state.meeting !== "vote" || !voter || voter.health === "dead" || this.votes.has(sessionId)) return;
    const votedFor = this.state.players.get(target);
    if (target !== SKIP && (!votedFor || votedFor.health === "dead")) return;
    this.votes.set(sessionId, target);
    voter.voted = true;
  }

  private allVoted(): boolean {
    let all = true;
    this.state.players.forEach((p, id) => {
      if (p.health !== "dead" && !this.votes.has(id)) all = false;
    });
    return all;
  }

  /** The vote's result, to everyone (GDD 16.3). The removed player goes when the meeting ends. */
  private showVoteResult() {
    const { removed, tally, skip } = countVotes(this.votes);
    this.removedId = removed;
    this.record.add({
      t: this.state.nightTime,
      kind: "meeting",
      caller: this.meetingCallerId,
      via: this.meetingBodyId ? "body" : "bell",
      votes: [...this.votes].map(([voter, target]) => ({ voter, target: target === SKIP ? SKIP_VOTE : target })),
      removed,
    });
    const name = (id: string) => this.state.players.get(id)?.name ?? "?";
    const m = this.settings;
    const msg: ServerMessages["meetingResult"] = {
      removed: removed ? name(removed) : null,
      role: removed && m.revealRole ? (this.sims.get(removed)?.role ?? "investigator") : null,
      tally: [...tally].map(([id, votes]) => ({ name: name(id), votes })),
      skip,
      votes: m.anonymousVoting ? null : [...this.votes].map(([voter, target]) => ({ voter: name(voter), target: target === SKIP ? "Skip" : name(target) })),
    };
    this.broadcast("meetingResult", msg);
  }

  /** Everyone goes back where they were; the reported body and the removed player are gone (GDD 16.3). */
  private endMeeting() {
    const s = this.state;
    // Someone voted out of a hiding spot leaves their items outside it, where others can reach.
    let itemsFallAt: { x: number; z: number } | null = null;
    for (const [id, sim] of this.sims) {
      const p = s.players.get(id);
      p && (p.voted = false);
      if (id === this.removedId && sim.beforeMeeting) {
        const was = sim.beforeMeeting;
        itemsFallAt = this.map.hidingSpots.find((h) => h.id === was.hidingSpot)?.exit ?? { x: was.x, z: was.z };
      }
      const back = sim.beforeMeeting;
      if (!p || !back) continue;
      sim.beforeMeeting = null;
      this.placePlayer(sim, p, back);
      // Back into the hiding spot, unless someone else took it meanwhile (they cannot: everyone was at the table).
      if (back.hidingSpot && id !== this.removedId) p.hidingSpot = back.hidingSpot;
    }
    const body = this.meetingBodyId && s.players.get(this.meetingBodyId);
    if (body) body.bodyGone = true;
    const removed = this.removedId && s.players.get(this.removedId);
    if (removed) {
      // Voted out: a Wisp now, whatever their role (GDD 16.3, 17). No body is left behind.
      this.dropRelic(this.removedId!, false);
      this.dropAllItems(this.removedId!, itemsFallAt ?? { x: removed.x, z: removed.z });
      this.becomeWisp(removed);
      this.record.add({ t: s.nightTime, kind: "death", who: this.removedId!, cause: "voted out" });
      removed.bodyGone = true;
    }
    s.meeting = "" satisfies MeetingStep;
    s.meetingLeft = 0;
    s.meetingCaller = "";
    s.meetingBody = "";
    this.meetingBodyId = null;
    this.removedId = null;
    this.votes.clear();
    this.lastMeetingEnd = s.nightTime;
    this.ghost.afterMeeting(config.ghost.postMeetingGraceSec);
    this.checkResult(false);
  }

  // ---------- Wisps and the Ouija board (GDD 17) ----------

  /** Dead: the body stays where it fell, and the player floats on from there as a Wisp. */
  private becomeWisp(player: Player) {
    player.health = "dead" satisfies Health;
    player.bleedLeft = 0;
    player.flashlightOn = false;
    player.bodyX = player.x;
    player.bodyZ = player.z;
  }

  private wispChangeFloor(sessionId: string, dir: 1 | -1) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (!sim || !player || player.health !== "dead" || this.state.meeting) return;
    const to = wispFloor(this.map, sim.move, dir);
    if (!to) return;
    this.closeTask(sessionId, "cancelled");
    this.placePlayer(sim, player, to);
  }

  private pushOuija(sessionId: string, target: string) {
    const sim = this.sims.get(sessionId);
    const wisp = this.state.players.get(sessionId);
    if (!sim || !wisp || wisp.health !== "dead" || !this.settings.ouija) return;
    if (this.state.meeting !== ("evidence" satisfies MeetingStep) || sim.ouijaPushed) return;
    const onto = this.state.players.get(target);
    if (target !== OUIJA_UNKNOWN && (!onto || onto.health === "dead")) return;
    sim.ouijaPushed = true;
    const msg: ServerMessages["ouijaMove"] = { target: target === OUIJA_UNKNOWN ? null : onto!.name };
    this.broadcast("ouijaMove", msg);
  }

  // ---------- The ritual (GDD Section 11) ----------

  /** Starts the ritual once it is ready and the circle is full, then fills or drains it. */
  private tickRitual(dt: number) {
    const s = this.state;
    // With a mystery, the right relic must be offered first (GDD 26.13).
    s.ritualReady = !this.relicDoorLocked() && s.tasksTotal > 0 && s.tasksDone >= s.tasksTotal && (!this.ghostSuspect || !!s.ghostNamed);
    s.circleNeeded = this.settings.circle === "auto" ? circleNeeded(s.players.size) : this.settings.circle;
    s.circleCount = this.playersInCircle();
    if (!s.ritualStarted && s.ritualReady && s.circleCount >= s.circleNeeded) s.ritualStarted = true;
    const t = s.nightTime;
    if (s.tasksTotal > 0 && s.tasksDone >= s.tasksTotal) this.record.once({ t, kind: "tasksFull" });
    if (this.map.relicDoor && !this.relicDoorLocked()) this.record.once({ t, kind: "basementOpen" });
    if (s.ritualStarted) this.record.once({ t, kind: "ritualStart" });
    if (!s.ritualStarted || s.ritualProgress >= 100) return;
    // A meeting will freeze it here instead (Phase 6). The ritual length becomes a lobby setting in Phase 7.
    const rate = ritualRatePct(s.circleCount, s.circleNeeded, this.settings.ritualSec);
    s.ritualProgress = Math.max(0, Math.min(100, s.ritualProgress + rate * dt));
  }

  /** Living, standing players inside the circle around the altar. Downed, dead and hidden players do not count. */
  private playersInCircle(): number {
    const altar = this.map.altar;
    if (!altar) return 0;
    let count = 0;
    this.state.players.forEach((p) => {
      if (p.health === "alive" && !p.hidingSpot && this.hearingDistance(p, altar) <= config.ritual.circleRadiusM) count++;
    });
    return count;
  }

  /**
   * Debug: every relic is placed, the relic door opens, everyone living stands in the circle,
   * and the ritual starts at the point where Taint becomes possible.
   */
  private debugStartRitual() {
    const altar = this.map.altar;
    if (!altar) return;
    this.debugOpenBasement();
    // Around the altar, halfway out to the circle's edge.
    const living = [...this.state.players].filter(([, p]) => p.health !== "dead");
    living.forEach(([id, p], i) => {
      const angle = (i / living.length) * Math.PI * 2;
      const r = config.ritual.circleRadiusM / 2;
      const sim = this.sims.get(id);
      if (sim) this.placePlayer(sim, p, { x: altar.x + Math.cos(angle) * r, z: altar.z + Math.sin(angle) * r });
    });
    if (this.ghostSuspect) this.state.ghostNamed = this.ghostSuspect.name;
    this.state.ritualStarted = true;
    this.state.ritualProgress = Math.max(this.state.ritualProgress, config.taint.minProgressPct);
  }

  /** Debug: every relic still about is placed, and the relic door opens. */
  private debugOpenBasement() {
    const door = this.map.doors.find((d) => d.id === this.map.relicDoor);
    for (const relic of this.relics) {
      if (relic.status === "crumbled") continue;
      relic.status = "placed";
      if (door) Object.assign(relic, { x: door.x, z: door.z });
      this.state.relics.get(relic.id)!.status = relic.status;
    }
    this.state.players.forEach((p) => (p.relic = ""));
    if (door) this.setDoor(door.id, true);
    if (this.openNav) this.ghost.setNav(this.openNav);
  }

  /** With the clock frozen, gaps measured on it (meetings, Taint, same victim) still run out. */
  private backdateClockTimers(sec: number) {
    this.lastTaintAt -= sec;
    if (this.lastMeetingEnd !== null) this.lastMeetingEnd -= sec;
    for (const sim of this.sims.values()) {
      sim.hitAt -= sec;
      sim.trappedAt -= sec;
    }
  }

  /** Every player dealt the possessed role is dead or has left. */
  private possessedGone(): boolean {
    if (!this.possessedDealt) return false;
    for (const [id, p] of this.state.players) if (p.health !== "dead" && this.sims.get(id)?.role === "possessed") return false;
    return true;
  }

  /** Ends the match once someone has won (GDD 18). Checked after the ritual, so finishing at dawn wins. */
  private checkResult(dawn: boolean) {
    let living = 0;
    this.state.players.forEach((p) => {
      if (p.health !== "dead") living++;
    });
    let livingPossessed = 0;
    this.state.players.forEach((p, id) => {
      if (p.health !== "dead" && this.sims.get(id)?.role === "possessed") livingPossessed++;
    });
    const counted = this.noInvestigators ? { livingInvestigators: 1, livingPossessed: 0 } : { livingInvestigators: living - livingPossessed, livingPossessed };
    const result = matchResult({ ritualComplete: this.state.ritualProgress >= 100, dawn, ...counted });
    if (!result) return;
    this.state.winner = result.winner;
    this.state.endReason = result.reason;
    this.state.part = "dawn";
    this.state.overtime = false;
    this.ghost.update(0, "dawn", this.state.players.size);
    const roles: ServerMessages["matchEnd"]["roles"] = [];
    this.state.players.forEach((p, id) => roles.push({ name: p.name, role: this.sims.get(id)?.role ?? "investigator" }));
    roles.push(...this.departed);
    const msg: ServerMessages["matchEnd"] = {
      ...result,
      roles,
      photos: this.photos.map((p) => p.photo),
      ghost: this.ghostSuspect?.name ?? null,
      timeline: timeline(this.record, this.cast, this.settings.anonymousVoting),
      awards: awards(this.record, this.cast),
    };
    const record = this.record;
    const cast = this.cast;
    const input = {
      settingsCode: this.state.settingsCode,
      settings: { ...this.settings },
      map: this.map.id,
      winner: result.winner,
      reason: result.reason,
      durationSec: Math.round(this.state.nightTime + this.overtimeUsed),
      ritualProgress: Math.round(this.state.ritualProgress),
    };
    this.pendingLog = (rematch) => HauntedRoom.matchLogSink(matchLog(record, cast, input, rematch));
    this.broadcast("matchEnd", msg);
  }

  /** At dawn, a running ritual with enough players in the circle gets up to overtimeSec more. */
  private overtimeHolds(): boolean {
    const s = this.state;
    return s.ritualStarted && s.ritualProgress < 100 && s.circleCount >= s.circleNeeded && this.overtimeUsed < config.match.overtimeSec;
  }

  /**
   * Applies queued movement inputs. Each player earns input time equal to the real time that
   * passed (server timers often fire late, so counting ticks would fall behind the client),
   * and may bank at most maxInputAheadSec, so a hacked client sending extra inputs
   * cannot move faster than the rules allow. Then runs health, breath and actions.
   */
  private tickPlayer(sim: PlayerSim, player: Player, elapsedSec: number) {
    sim.budget = Math.min(sim.budget + elapsedSec, config.net.maxInputAheadSec);
    sim.noiseM = 0;
    const startX = sim.move.x;
    const startZ = sim.move.z;
    const mode = this.moveMode(player);
    let lastInput: MoveInput | null = null;

    while (sim.inputs.length > 0 && sim.budget >= SIM_DT - 1e-9) {
      const input = sim.inputs.shift()!;
      if (input.seq <= player.lastSeq) continue; // duplicate or old
      const before = sim.move;
      sim.move = stepMovement(sim.move, input, SIM_DT, mode === "wisp" ? this.wispCollide : sim.collide, mode);
      sim.budget -= SIM_DT;
      player.lastSeq = input.seq;
      player.yaw = input.yaw;
      player.pitch = input.pitch;
      lastInput = input;
      if (sim.move.x !== before.x || sim.move.z !== before.z) {
        sim.noiseM = Math.max(sim.noiseM, this.movementNoise(input, mode, before, sim.move));
      }
    }

    player.x = sim.move.x;
    player.z = sim.move.z;
    player.crouching = sim.move.crouching;
    player.stamina = sim.move.stamina;
    player.regenWait = sim.move.regenWait;

    const moved = Math.hypot(sim.move.x - startX, sim.move.z - startZ) > 1e-3;
    this.tickHealth(sim, player, elapsedSec);
    this.tickBreath(sim, player, lastInput, elapsedSec);
    this.tickAction(sim, player, moved, elapsedSec);
    if (sim.task) {
      sim.task.elapsed += elapsedSec;
      // Walking away or being downed closes the minigame; the task must be restarted (GDD 9).
      // A small drift (steps still on the way when E was pressed) does not count.
      const at = this.activityAt(sim.task);
      const away = !at || Math.hypot(at.x - sim.move.x, at.z - sim.move.z) > at.rangeM;
      if (away || player.health === "downed") this.closeTask(this.sessionOf(sim), "cancelled");
    }
  }

  private moveMode(player: Player): MoveMode {
    // Everyone stays at the table through a meeting.
    if (this.state.meeting) return "frozen";
    if (player.health === "dead") return "wisp";
    if (player.health === "downed") return "crawl";
    if (player.hidingSpot) return "frozen";
    // A heavy thing is always the one in hand (hold keeps it there), so what is held says it.
    return player.relic || HauntedRoom.heavy(player.holding) ? "carry" : "normal";
  }

  /** How far a step of movement can be heard (GDD Section 12.2). */
  private movementNoise(input: MoveInput, mode: MoveMode, before: MoveState, after: MoveState): number {
    const h = config.ghost.hearingM;
    // A Wisp makes no sound (GDD 17).
    if (mode === "wisp") return 0;
    if (mode === "crawl" || after.crouching) return h.crouch;
    // Same rule as stepMovement: running needs stamina left at the start of the step.
    return input.run && before.stamina > 0 ? h.run : h.walk;
  }

  // ---------- Voice (GDD Section 13, PRD Section 10.5) ----------

  /**
   * Every subscriptionRefreshMs: read each player's real loudness, run mic checks, track lost
   * mics, let the ghost hear voices, and decide who hears whom and how loud.
   */
  private tickVoice(dt: number) {
    if (!this.voice.enabled) return;
    const v = config.voice;

    for (const [id, sim] of this.sims) {
      const player = this.state.players.get(id);
      if (!player) continue;
      const db = this.voice.levelDbfs(id);
      sim.voiceLevel = classifyVoice(db, sim.normalDbfs ?? v.defaultNormalDbfs);
      if (sim.voiceLevel === "shout" && this.nightStarted && player.health === "alive") this.record.shout(id, dt);
      sim.recentLevels.push(sim.voiceLevel);
      const keep = Math.max(1, Math.round((v.levelHoldSec * 1000) / v.subscriptionRefreshMs));
      while (sim.recentLevels.length > keep) sim.recentLevels.shift();

      if (sim.micCheck) {
        sim.micCheck.samples.push(db);
        sim.micCheck.elapsed += dt;
        if (sim.micCheck.elapsed >= v.micCheckSec) this.finishMicCheck(id, sim);
      }

      if (this.voice.micLive(id)) {
        sim.micDeadSec = 0;
        if (sim.micLost) this.setMicLost(id, sim, false);
      } else {
        sim.micDeadSec += dt;
        if (!sim.micLost && sim.micDeadSec >= v.micLostAfterSec) this.setMicLost(id, sim, true);
      }

      // A lost mic counts as talking normally, so turning it off never hides you (GDD 13).
      const level: VoiceLevel = sim.micLost ? (v.micLostCountsAs as VoiceLevel) : sim.voiceLevel;
      // Ghost hears real mic off: voices make no noise for the ghost (GDD 20.3, 26.14).
      sim.voiceNoiseM = player.health === "dead" || !this.settings.ghostHearsMic ? 0 : ghostHearRangeM(level);
    }

    for (const client of this.clients) this.routeVoices(client);
  }

  private finishMicCheck(id: string, sim: PlayerSim) {
    const samples = sim.micCheck!.samples;
    sim.micCheck = null;
    const normal = calibrateNormal(samples, config.voice.subscriptionRefreshMs / 1000);
    const client = this.clients.find((c) => c.sessionId === id);
    let result: ServerMessages["micCheck"];
    if (normal === null) {
      result = { ok: false, reason: "We could not hear you. Check your microphone and read the sentence out loud." };
    } else {
      sim.normalDbfs = normal;
      result = { ok: true, normalDbfs: normal };
    }
    client?.send("micCheck", result);
  }

  private setMicLost(id: string, sim: PlayerSim, lost: boolean) {
    sim.micLost = lost;
    const msg: ServerMessages["micLost"] = { lost };
    this.clients.find((c) => c.sessionId === id)?.send("micLost", msg);
  }

  /**
   * Who this listener hears and how loud. The living hear the living within routeRangeM
   * (the volume curve does the rest); the dead hear only the dead, at full volume.
   */
  private routeVoices(client: Client) {
    const listener = this.state.players.get(client.sessionId);
    if (!listener) return;
    const listenerDead = listener.health === "dead";
    const speakers = new Set<string>();
    const mix: ServerMessages["voiceMix"] = {};

    for (const [id, sim] of this.sims) {
      if (id === client.sessionId) continue;
      const speaker = this.state.players.get(id);
      if (!speaker) continue;
      const speakerDead = speaker.health === "dead";
      if (speakerDead !== listenerDead) continue;
      const boost = playbackBoost(sim.normalDbfs);
      if (listenerDead) {
        speakers.add(id);
        mix[id] = [1, 0, boost];
        continue;
      }
      // Meetings: everyone hears everyone at full volume (GDD 12.6).
      if (this.state.meeting) {
        speakers.add(id);
        mix[id] = [1, 0, boost];
        continue;
      }
      const dist = this.hearingDistance(speaker, listener);
      if (dist > config.voice.routeRangeM) continue;
      speakers.add(id);
      const wall = !this.physics.lineOfSight(listener, speaker, VOICE_SIGHT_HEIGHT_M);
      mix[id] = [voiceVolume(dist, speakingLevel(sim.recentLevels), wall), wall ? 1 : 0, boost];
    }

    this.voice.route(client.sessionId, speakers);
    client.send("voiceMix", mix);
  }

  // ---------- Health (GDD Section 7) ----------

  private tickHealth(sim: PlayerSim, player: Player, dt: number) {
    // Bleeding out waits for the meeting too.
    if (this.state.meeting) return;
    if (sim.immuneLeft > 0) sim.immuneLeft = Math.max(0, sim.immuneLeft - dt);
    if (player.health !== "downed") return;
    player.bleedLeft = Math.max(0, player.bleedLeft - dt);
    if (player.bleedLeft <= 0) {
      this.becomeWisp(player);
      this.record.add({ t: this.state.nightTime, kind: "death", who: this.idOf(player), cause: "bled out" });
    }
  }

  /** The ghost caught this player. */
  private downPlayer(sessionId: string) {
    const player = this.state.players.get(sessionId);
    const sim = this.sims.get(sessionId);
    if (!player || !sim || player.health !== "alive") return;
    if (player.hidingSpot) {
      // Pulled out of the hiding spot.
      const spot = this.map.hidingSpots.find((s) => s.id === player.hidingSpot);
      if (spot) sim.move = { ...sim.move, x: spot.exit.x, z: spot.exit.z };
      player.hidingSpot = "";
    }
    player.health = "downed" satisfies Health;
    this.record.add({ t: this.state.nightTime, kind: "downed", who: sessionId });
    player.bleedLeft = config.health.bleedOutSec;
    sim.hitAt = this.state.nightTime;
    sim.flashlightBeforeDowned = player.flashlightOn;
    player.flashlightOn = false;
    player.holdingBreath = false;
    this.clearAction(sim, player);
    // A downed player drops what they carry (GDD 10).
    this.dropRelic(sessionId, false);
    this.dropAllItems(sessionId, sim.move);
  }

  // ---------- Hold breath while hiding (GDD Section 6) ----------

  private tickBreath(sim: PlayerSim, player: Player, input: MoveInput | null, dt: number) {
    const wantsHold = !!player.hidingSpot && player.health === "alive" && (input?.run ?? player.holdingBreath);
    if (player.holdingBreath) {
      sim.breathLeft -= dt;
      if (!wantsHold || sim.breathLeft <= 0) {
        player.holdingBreath = false;
        player.breathCooldown = config.movement.breathCooldownSec;
      }
    } else {
      player.breathCooldown = Math.max(0, player.breathCooldown - dt);
      if (wantsHold && player.breathCooldown <= 0) {
        player.holdingBreath = true;
        sim.breathLeft = config.movement.breathHoldSec;
      }
    }
    if (player.hidingSpot) sim.noiseM = player.holdingBreath ? 0 : config.ghost.hearingM.hiddenBreath;
  }

  // ---------- Holding E (GDD Sections 6 and 7) ----------

  /** E pressed: pick the action for where this player is standing. */
  private startUse(sessionId: string) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (!sim || !player || sim.action || this.state.winner || this.state.meeting) return;
    const here = { x: sim.move.x, z: sim.move.z };
    // A Wisp can still do tasks, and touch nothing else (GDD 17).
    if (player.health === "dead") {
      if (this.playing && this.settings.wispTasks) this.openTask(sessionId, sim, player, here.x, here.z);
      return;
    }
    if (player.health !== "alive") return;
    if (!this.playing) {
      this.toggleNearestDoor(here.x, here.z);
      return;
    }

    if (player.hidingSpot) {
      this.setAction(sim, player, { kind: "unhide", elapsed: 0 });
      return;
    }

    let reviveId: string | null = null;
    let best: number = config.interact.reviveRangeM;
    this.state.players.forEach((p, id) => {
      const d = Math.hypot(p.x - here.x, p.z - here.z);
      if (id !== sessionId && p.health === "downed" && d <= best) {
        best = d;
        reviveId = id;
      }
    });
    if (reviveId) {
      this.setAction(sim, player, { kind: "revive", targetId: reviveId, elapsed: 0 });
      return;
    }

    // Report a body, or ring the bell: both call a meeting (GDD 16.1).
    const bodyId = this.bodyNear(sessionId, here);
    const bell = this.map.bell;
    const nearBell = !!bell && this.hearingDistance(here, bell) <= config.interact.rangeM;
    if (!bodyId && nearBell && player.bellUses <= 0) {
      const msg: ServerMessages["meetingRefused"] = { reason: "You have used your bell. Each player has their own." };
      this.clients.find((c) => c.sessionId === sessionId)?.send("meetingRefused", msg);
      return;
    }
    const atBell = nearBell && player.bellUses > 0;
    if (bodyId || atBell) {
      if (this.refuseMeeting(sessionId)) return;
      this.setAction(sim, player, bodyId ? { kind: "report", targetId: bodyId, elapsed: 0 } : { kind: "ringBell", elapsed: 0 });
      return;
    }

    // Put out black flames on the altar with a handful of salt (GDD 11).
    const altar = this.map.altar;
    if (this.state.taintLeft > 0 && altar && player.salt >= config.taint.cleanseSaltCost && this.hearingDistance(here, altar) <= config.ritual.circleRadiusM) {
      this.setAction(sim, player, { kind: "cleanse", elapsed: 0 });
      return;
    }
    // Offer a relic on the altar: the team's answer to who the ghost was (GDD 26.13).
    const offerId = this.relicToOffer(here);
    if (offerId) {
      this.setAction(sim, player, { kind: "offer", relicId: offerId, elapsed: 0 });
      return;
    }
    // Fix the fuse box in a blackout (GDD 14.2).
    const fuse = this.map.fuseBox;
    if (this.state.blackout && fuse && this.hearingDistance(here, fuse) <= config.interact.rangeM) {
      this.setAction(sim, player, { kind: "fixFuse", elapsed: 0 });
      return;
    }
    // Push on a slammed door; it breaks open when enough players push together (GDD 14.2).
    const locked = this.nearestDoor(here.x, here.z);
    if (locked && this.state.doors.get(locked)?.locked) {
      this.setAction(sim, player, { kind: "breakDoor", doorId: locked, elapsed: 0 });
      return;
    }

    if (this.pickUpRelic(player, here.x, here.z)) return;
    if (player.relic && this.nearRelicDoor(here.x, here.z)) {
      this.setAction(sim, player, { kind: "placeRelic", elapsed: 0 });
      return;
    }
    if (this.pickUpItem(sessionId, player, here)) return;
    if (this.pickUpSalt(player, here.x, here.z)) return;
    if (this.openTask(sessionId, sim, player, here.x, here.z)) return;
    if (this.openRelicSpot(sessionId, sim, player, here.x, here.z)) return;

    const spot = this.nearestFreeHidingSpot(here.x, here.z);
    if (spot) {
      this.setAction(sim, player, { kind: "hide", spotId: spot.id, elapsed: 0 });
      return;
    }

    this.toggleNearestDoor(here.x, here.z);
  }

  private nearestFreeHidingSpot(x: number, z: number) {
    let found: (typeof this.map.hidingSpots)[number] | undefined;
    let best: number = config.interact.hideRangeM;
    for (const spot of this.map.hidingSpots) {
      const d = Math.hypot(spot.exit.x - x, spot.exit.z - z);
      if (d > best) continue;
      let taken = false;
      this.state.players.forEach((p) => {
        if (p.hidingSpot === spot.id) taken = true;
      });
      if (!taken) {
        best = d;
        found = spot;
      }
    }
    return found;
  }

  private setAction(sim: PlayerSim, player: Player, action: Action) {
    sim.action = action;
    player.action = action.kind satisfies PlayerAction;
    player.actionProgress = 0;
  }

  private clearAction(sim: PlayerSim, player: Player) {
    sim.action = null;
    player.action = "";
    player.actionProgress = 0;
  }

  /** E released. */
  private cancelAction(sessionId: string) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (sim && player && sim.action) this.clearAction(sim, player);
  }

  private tickAction(sim: PlayerSim, player: Player, moved: boolean, dt: number) {
    const action = sim.action;
    if (!action) return;
    // Moving or being downed cancels any timed action (GDD Section 7).
    if (moved || player.health !== "alive") return this.clearAction(sim, player);

    if (action.kind === "revive") {
      const target = this.state.players.get(action.targetId);
      const near = target && Math.hypot(target.x - sim.move.x, target.z - sim.move.z) <= config.interact.reviveRangeM;
      if (!target || target.health !== "downed" || !near) return this.clearAction(sim, player);
    }

    if (action.kind === "report" && this.bodyNear(this.sessionOf(sim), sim.move) !== action.targetId) return this.clearAction(sim, player);
    if (action.kind === "breakDoor" && !this.state.doors.get(action.doorId)?.locked) return this.clearAction(sim, player);
    if (action.kind === "fixFuse" && !this.state.blackout) return this.clearAction(sim, player);
    if (action.kind === "cleanse" && this.state.taintLeft <= 0) return this.clearAction(sim, player);
    if (action.kind === "offer" && this.relicToOffer(sim.move) !== action.relicId) return this.clearAction(sim, player);
    // A slammed door gives only to enough players pushing together.
    if (action.kind === "breakDoor" && this.pushers(action.doorId) < config.powers.slamDoor.breakPushers) return;

    action.elapsed += dt;
    const duration = ACTION_SECONDS[action.kind];
    player.actionProgress = Math.min(1, action.elapsed / duration);
    if (action.elapsed < duration) return;

    this.clearAction(sim, player);
    if (action.kind === "revive") this.revive(action.targetId, this.idOf(player));
    else if (action.kind === "hide") this.hide(sim, player, action.spotId);
    else if (action.kind === "salt") this.pourSalt(player);
    else if (action.kind === "placeRelic") this.placeRelic(player);
    else if (action.kind === "breakDoor") this.unlockDoor(action.doorId, true);
    else if (action.kind === "fixFuse") this.endBlackout();
    else if (action.kind === "ringBell" || action.kind === "report") {
      // A hunt may have begun while E was held.
      const id = this.sessionOf(sim);
      if (this.refuseMeeting(id)) return;
      if (action.kind === "ringBell") player.bellUses -= 1;
      this.startMeeting(id, action.kind === "report" ? action.targetId : null);
    }
    else if (action.kind === "cleanse") {
      player.salt -= config.taint.cleanseSaltCost;
      this.state.taintLeft = 0;
    } else if (action.kind === "offer") this.offer(this.sessionOf(sim), player, action.relicId);
    else this.unhide(sim, player);
  }

  /**
   * The relic on the altar nearest this spot, if an offering can be made here now: the basement
   * is open, nobody has named the ghost yet, the altar is not waiting after a wrong one, and the
   * spot is in the circle and close to that relic's stand.
   */
  private relicToOffer(here: { x: number; z: number }): string | null {
    const altar = this.map.altar;
    const s = this.state;
    if (!this.ghostSuspect || !altar || s.ghostNamed || s.ritualStarted || s.altarWait > 0 || this.relicDoorLocked()) return null;
    if (this.hearingDistance(here, altar) > config.ritual.circleRadiusM) return null;
    const stands = altarStands(altar, this.relics.length);
    let found: string | null = null;
    let best: number = config.interact.rangeM;
    this.relics.forEach((relic, i) => {
      const d = this.hearingDistance(here, stands[i]!);
      if (relic.status === "placed" && d <= best) {
        best = d;
        found = relic.id;
      }
    });
    return found;
  }

  /**
   * The offering is made (GDD 26.13). The ghost's own belonging names it, and the ritual may
   * start. Any other crumbles to dust, the ghost hunts the one who offered it at once, and the
   * altar takes nothing for wrongWaitSec.
   */
  private offer(sessionId: string, player: Player, relicId: string) {
    const relic = this.relics.find((r) => r.id === relicId);
    const shown = this.state.relics.get(relicId);
    const ghost = this.ghostSuspect;
    if (!relic || !shown || !ghost || relic.status !== "placed") return;
    const right = shown.name === ghost.belonging;
    if (right) {
      this.state.ghostNamed = ghost.name;
    } else {
      relic.status = "crumbled";
      shown.status = relic.status;
      this.state.altarWait = config.mystery.wrongWaitSec;
      this.ghost.huntNow({ id: sessionId, x: player.x, z: player.z }, summonSpots(player));
    }
    const msg: ServerMessages["offering"] = { by: player.name, relic: shown.name, right, ghost: right ? ghost.name : null };
    this.broadcast("offering", msg);
  }

  private revive(targetId: string, by: string) {
    const target = this.state.players.get(targetId);
    const sim = this.sims.get(targetId);
    if (!target || !sim || target.health !== "downed") return;
    this.record.add({ t: this.state.nightTime, kind: "revive", by, who: targetId });
    target.health = "alive";
    target.bleedLeft = 0;
    target.flashlightOn = sim.flashlightBeforeDowned;
    sim.immuneLeft = config.health.postReviveImmunitySec;
  }

  private hide(sim: PlayerSim, player: Player, spotId: string) {
    const spot = this.map.hidingSpots.find((s) => s.id === spotId);
    if (!spot) return;
    let taken = false;
    this.state.players.forEach((p) => {
      if (p.hidingSpot === spotId) taken = true;
    });
    if (taken) return;
    player.hidingSpot = spotId;
    sim.move = { ...sim.move, x: spot.x, z: spot.z };
    player.x = spot.x;
    player.z = spot.z;
  }

  private unhide(sim: PlayerSim, player: Player) {
    const spot = this.map.hidingSpots.find((s) => s.id === player.hidingSpot);
    player.hidingSpot = "";
    player.holdingBreath = false;
    if (!spot) return;
    sim.move = { ...sim.move, x: spot.exit.x, z: spot.exit.z };
    player.x = spot.exit.x;
    player.z = spot.exit.z;
  }

  // ---------- Tasks (GDD Section 9) ----------

  private sessionOf(sim: PlayerSim): string {
    for (const [id, s] of this.sims) if (s === sim) return id;
    return "";
  }

  private sendTasks(sessionId: string) {
    const sim = this.sims.get(sessionId);
    if (!sim) return;
    const list: TaskEntry[] = sim.tasks.map((t) => {
      const def = this.map.tasks.find((d) => d.id === t.stationId)!;
      const entry: TaskEntry = { stationId: t.stationId, name: def.name, room: def.room, done: t.done };
      if (this.trialOf(def)) entry.trial = true;
      return entry;
    });
    const msg: ServerMessages["tasks"] = { list };
    this.clients.find((c) => c.sessionId === sessionId)?.send("tasks", msg);
  }

  /** E at a station where you have an unfinished task: open its minigame. */
  private openTask(sessionId: string, sim: PlayerSim, player: Player, x: number, z: number): boolean {
    if (sim.task) return false;
    for (const task of sim.tasks) {
      if (task.done) continue;
      const def = this.map.tasks.find((d) => d.id === task.stationId);
      if (!def || Math.hypot(def.x - x, def.z - z) > config.tasks.useRangeM) continue;
      // E was for this task: it must not go on to a door or a hiding place.
      if (!this.hasErrandItem(sessionId, player, def, task)) {
        this.bagRefused(sessionId, def.trial!.errand!.missing);
        return true;
      }
      const brought = this.bring(sessionId, player, def, task);
      // The new tasks keep what you have done when you step away.
      sim.task = { kind: "task", stationId: def.id, elapsed: this.trialOf(def) ? (task.workedSec ?? 0) : 0, noiseAt: -Infinity };
      player.action = "task";
      player.actionProgress = 0;
      const msg: ServerMessages["taskOpen"] = { stationId: def.id, minigame: def.minigame, title: def.name };
      if (this.trialOf(def)) msg.trial = true;
      if (brought !== undefined) {
        msg.brought = brought;
        msg.need = this.needOf(def, task);
      }
      this.clients.find((c) => c.sessionId === sessionId)?.send("taskOpen", msg);
      return true;
    }
    return false;
  }

  /**
   * The client says the minigame is finished. The server only accepts it if that task is open,
   * enough time has passed for the minigame, and the player is still at the station.
   */
  private finishTask(sessionId: string, stationId: string) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (!sim || !player || sim.task?.stationId !== stationId) return;
    const at = this.activityAt(sim.task);
    const tooFast = sim.task.elapsed < this.taskMinSec(sim.task);
    const tooFar = !at || Math.hypot(at.x - player.x, at.z - player.z) > at.rangeM;
    if (tooFast || tooFar || player.health === "downed") return this.closeTask(sessionId, "cancelled");
    if (sim.task.kind === "relic") return this.finishSearch(sessionId, sim, player, stationId);

    const def = this.map.tasks.find((d) => d.id === stationId)!;
    const task = sim.tasks.find((t) => t.stationId === stationId);
    // A task that needs several (the furnace's coal) has used them up at it: it is done only with all of them brought.
    const short = !!task && this.severalOf(def) && player.health !== "dead" && (task.brought ?? 0) < this.needOf(def, task);
    if (short || !this.hasErrandItem(sessionId, player, def, task)) return this.closeTask(sessionId, "cancelled");

    if (task && !task.done) {
      task.done = true;
      // A possessed player's task is fake: it looks done to them, but the bar does not move (GDD 9).
      if (sim.role === "investigator") this.state.tasksDone += 1;
      if (def.visible) this.state.stations.get(stationId)!.done = true;
      // A clue task shows who the ghost was, and the clue stays for everyone (GDD 26.13).
      const station = this.state.stations.get(stationId)!;
      if (this.ghostSuspect && sim.role === "investigator" && !station.clue && this.ghostSuspect.clues[def.minigame]) station.clue = this.ghostSuspect.id;
    }
    this.closeTask(sessionId, "done");
    this.sendTasks(sessionId);
  }

  /**
   * The shortest time the server accepts for finishing. Searching a place in a group is short;
   * taking the relic is the full time, counted from when the search started.
   */
  private taskMinSec(task: NonNullable<PlayerSim["task"]>): number {
    if (task.kind === "task") return config.tasks.serverMinSec;
    const grouped = this.state.searchPlaces.has(task.stationId);
    return grouped && !task.found ? config.relics.search.serverMinSec : config.relics.serverMinSec;
  }

  /** A noisy minigame went wrong (GDD 9): the ghost may hear it, and so do players nearby. */
  private taskNoise(sessionId: string) {
    const sim = this.sims.get(sessionId);
    if (sim?.task?.kind === "relic") {
      // Digging too hard throws soil about (GDD 26.5).
      if (sim.task.elapsed - sim.task.noiseAt < config.tasks.noiseCooldownSec) return;
      sim.task.noiseAt = sim.task.elapsed;
      return this.searchNoise(sessionId, sim.task.stationId);
    }
    const def = sim?.task?.kind === "task" ? this.map.tasks.find((d) => d.id === sim.task!.stationId) : undefined;
    if (!sim?.task || !def?.noisy) return;
    if (sim.task.elapsed - sim.task.noiseAt < config.tasks.noiseCooldownSec) return;
    sim.task.noiseAt = sim.task.elapsed;
    const radiusM = config.tasks.noisyFailGhostHearM;
    this.noises.push({ x: def.x, z: def.z, radiusM });
    const msg: ServerMessages["taskNoise"] = { x: def.x, z: def.z, minigame: def.minigame };
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (client.sessionId !== sessionId && p && this.hearingDistance(p, def) <= radiusM) client.send("taskNoise", msg);
    }
  }

  /** Where a minigame is done, and how far you may stand from it. */
  private activityAt(task: NonNullable<PlayerSim["task"]>): { x: number; z: number; rangeM: number } | null {
    if (task.kind === "relic") {
      const at = this.searchPlace(task.stationId);
      return at ? { x: at.place.x, z: at.place.z, rangeM: config.relics.useRangeM } : null;
    }
    const def = this.map.tasks.find((d) => d.id === task.stationId);
    return def ? { x: def.x, z: def.z, rangeM: config.tasks.useRangeM } : null;
  }

  // ---------- Relics (GDD Section 10) ----------

  /**
   * E at a place to search, with empty hands. Every unsearched place in a group can be searched,
   * whether or not the relic is there (GDD 26.5). A spot with one place opens only while it
   * still hides a relic.
   */
  private openRelicSpot(sessionId: string, sim: PlayerSim, player: Player, x: number, z: number): boolean {
    if (sim.task || player.relic) return false;
    for (const spot of this.map.relicSpots) {
      for (const place of spot.places ?? []) {
        if (this.state.searchPlaces.get(place.id)?.searched || Math.hypot(place.x - x, place.z - z) > config.relics.useRangeM) continue;
        sim.task = { kind: "relic", stationId: place.id, elapsed: 0, noiseAt: -Infinity, found: false };
        player.action = "task";
        player.actionProgress = 0;
        const msg: ServerMessages["taskOpen"] = { stationId: place.id, minigame: spot.minigame, title: spot.label };
        this.clients.find((c) => c.sessionId === sessionId)?.send("taskOpen", msg);
        return true;
      }
    }
    for (const relic of this.relics) {
      if (relic.status !== "hidden" || Math.hypot(relic.x - x, relic.z - z) > config.relics.useRangeM) continue;
      const spot = this.map.relicSpots.find((s) => s.id === relic.spotId)!;
      if (spot.places) continue;
      sim.task = { kind: "relic", stationId: spot.id, elapsed: 0, noiseAt: -Infinity };
      player.action = "task";
      player.actionProgress = 0;
      const msg: ServerMessages["taskOpen"] = { stationId: spot.id, minigame: spot.minigame, title: spot.label };
      this.clients.find((c) => c.sessionId === sessionId)?.send("taskOpen", msg);
      return true;
    }
    return false;
  }

  /**
   * A search or taking minigame is finished. An empty place is marked searched and makes a
   * small noise. At the relic's place the first finish only finds it (the client keeps going),
   * and the second takes it, unless someone was quicker (GDD 26.5).
   */
  private finishSearch(sessionId: string, sim: PlayerSim, player: Player, placeId: string) {
    const relic = this.relics.find((r) => r.placeId === placeId && r.status === "hidden");
    const grouped = this.state.searchPlaces.has(placeId);
    if (grouped && !relic) {
      this.state.searchPlaces.get(placeId)!.searched = true;
      this.searchNoise(sessionId, placeId);
      return this.closeTask(sessionId, "empty");
    }
    if (!relic || player.relic) return this.closeTask(sessionId, "cancelled");
    if (grouped && !sim.task!.found) {
      sim.task!.found = true;
      const msg: ServerMessages["searchFound"] = { stationId: placeId };
      this.clients.find((c) => c.sessionId === sessionId)?.send("searchFound", msg);
      return;
    }
    if (grouped) this.state.searchPlaces.get(placeId)!.searched = true;
    this.carry(player, relic);
    this.closeTask(sessionId, "done");
  }

  /** Searching makes a small noise the ghost and nearby players hear (GDD 26.5). */
  private searchNoise(sessionId: string, placeId: string) {
    const at = this.searchPlace(placeId);
    if (!at) return;
    const radiusM = config.relics.search.noiseM;
    this.noises.push({ x: at.place.x, z: at.place.z, radiusM });
    const msg: ServerMessages["taskNoise"] = { x: at.place.x, z: at.place.z, minigame: at.spot.minigame };
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (client.sessionId !== sessionId && p && this.hearingDistance(p, at.place) <= radiusM) client.send("taskNoise", msg);
    }
  }

  /** A place to search by id, with its spot: a place in a group, or a spot with one place. */
  private searchPlace(id: string) {
    for (const spot of this.map.relicSpots) {
      const place = searchPlaces(spot).find((p) => p.id === id);
      if (place) return { spot, place };
    }
    return null;
  }

  private carry(player: Player, relic: RelicSim) {
    relic.status = "carried";
    player.relic = relic.id;
    const shown = this.state.relics.get(relic.id)!;
    shown.status = relic.status;
    shown.carrier = player.name;
  }

  /** E next to a dropped relic, with empty hands: pick it up straight away. */
  private pickUpRelic(player: Player, x: number, z: number): boolean {
    if (player.relic || this.bigOf(this.idOf(player))) return false;
    const relic = this.relics.find((r) => r.status === "dropped" && Math.hypot(r.x - x, r.z - z) <= config.relics.useRangeM);
    if (!relic) return false;
    this.carry(player, relic);
    this.showHand(this.idOf(player), { move: "take", id: relic.id, kind: "relic", x: relic.x, z: relic.z });
    return true;
  }

  private nearRelicDoor(x: number, z: number): boolean {
    const door = this.map.doors.find((d) => d.id === this.map.relicDoor);
    return !!door && Math.hypot(door.x - x, door.z - z) <= config.interact.rangeM;
  }

  /** The held relic goes into a slot of the relic door for good. The last one opens the basement (GDD 10). */
  private placeRelic(player: Player) {
    const relic = this.relics.find((r) => r.id === player.relic);
    const door = this.map.doors.find((d) => d.id === this.map.relicDoor);
    if (!relic || !door || !this.nearRelicDoor(player.x, player.z)) return;
    player.relic = "";
    relic.status = "placed";
    this.record.add({ t: this.state.nightTime, kind: "relicPlaced", by: this.idOf(player) });
    relic.x = door.x;
    relic.z = door.z;
    this.state.relics.get(relic.id)!.status = relic.status;
    if (this.relicDoorLocked()) return;
    this.setDoor(door.id, true);
    if (this.openNav) this.ghost.setNav(this.openNav);
  }

  /** The relic door stays shut until every relic is placed. */
  private relicDoorLocked(): boolean {
    // A relic that crumbled on the altar was placed first.
    return !!this.map.relicDoor && this.relics.some((r) => r.status !== "placed" && r.status !== "crumbled");
  }

  /**
   * The relic falls where the player stands: on purpose with G (which makes a noise, GDD 10),
   * or because they were downed or left. Tab then shows "Dropped, last carried by" them.
   */
  private dropRelic(sessionId: string, onPurpose: boolean) {
    const player = this.state.players.get(sessionId);
    const relic = player && this.relics.find((r) => r.id === player.relic);
    if (!player || !relic) return;
    if (onPurpose && player.health !== "alive") return;
    player.relic = "";
    relic.status = "dropped";
    relic.x = player.x;
    relic.z = player.z;
    this.state.relics.get(relic.id)!.status = relic.status;
    if (!onPurpose) return;
    this.showHand(sessionId, { move: "drop", id: relic.id, kind: "relic", x: relic.x, z: relic.z });
    const radiusM = config.relics.dropGhostHearM;
    this.noises.push({ x: relic.x, z: relic.z, radiusM });
    const msg: ServerMessages["relicDrop"] = { x: relic.x, z: relic.z };
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (p && this.hearingDistance(p, relic) <= radiusM) client.send("relicDrop", msg);
    }
  }

  /** Each player hears hidden relics within whisper range and sees dropped ones within sight. */
  private sendRelicsNear() {
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (!p) continue;
      const list: RelicNear[] = [];
      for (const r of this.relics) {
        const d = this.hearingDistance(r, p);
        if (r.status === "hidden" && d <= config.relics.whisperM) list.push({ id: r.id, x: r.x, z: r.z, hidden: true, spotId: r.spotId });
        else if (r.status === "dropped" && d <= config.relics.seeDroppedM) list.push({ id: r.id, x: r.x, z: r.z, hidden: false, spotId: "" });
      }
      const msg: ServerMessages["relicsNear"] = { list };
      client.send("relicsNear", msg);
    }
  }

  // ---------- The bag (GDD 26.18) ----------

  private spawnItem(kind: ItemKind, x: number, z: number, heightM = 0) {
    this.items.push({ id: `I${++this.itemCounter}`, kind, owner: "", x, z, homeX: x, homeZ: z, heightM, homeHeightM: heightM, lostSec: 0 });
  }

  /**
   * The things tonight's new tasks need, one for each player who has the task. The possessed's
   * fake ones too: having none to find would give them away (docs/plans/tasks-v2.md, conflict 7).
   */
  private spawnErrandItems() {
    if (!this.trialTasks) return;
    for (const def of this.map.tasks) {
      const errand = def.trial?.errand;
      if (!errand) continue;
      // As many as each who has the task needs; those already set down at a task count as there.
      const mine = [...this.sims.values()].flatMap((s) => s.tasks.filter((t) => t.stationId === def.id));
      const needed = mine.filter((t) => !t.done).reduce((n, t) => n + this.needOf(def, t), 0);
      const brought = mine.reduce((n, t) => n + (t.brought ?? 0), 0);
      const there = this.items.filter((i) => i.kind === errand.item).length + brought;
      for (let n = there; n < needed; n++) {
        const free = errand.places.filter((p) => !this.items.some((i) => i.homeX === p.x && i.homeZ === p.z));
        const from = free.length ? free : errand.places;
        const place = from[Math.floor(Math.random() * from.length)]!;
        this.spawnItem(errand.item, place.x, place.z, place.heightM);
      }
    }
  }

  /** The new version of this task, if this room is for trying it. */
  private trialOf(def: TaskStationDef | undefined) {
    return this.trialTasks ? def?.trial : undefined;
  }

  /** The task may need several of its errand's item (the furnace's coal), so they are set down at it one at a time. */
  private severalOf(def: TaskStationDef): boolean {
    const errand = this.trialOf(def)?.errand;
    return (errand?.count ?? 1) > 1 || errand?.usedUp === true;
  }

  /** How many of its errand's item this task needs: rolled once (GDD 26.18: the furnace wants one scuttle or two). */
  private needOf(def: TaskStationDef, task: { need?: number }): number {
    const errand = this.trialOf(def)?.errand;
    const most = errand?.count ?? 1, least = Math.min(most, errand?.countMin ?? most);
    if (task.need === undefined) task.need = this.errandNeed > 0 ? Math.min(most, Math.max(least, this.errandNeed)) : least + Math.floor(Math.random() * (most - least + 1));
    return task.need;
  }

  /** They have what the task needs, or brought some of it already. A Wisp needs nothing (GDD 17: it touches nothing but tasks). */
  private hasErrandItem(sessionId: string, player: Player, def: TaskStationDef, task?: { brought?: number }): boolean {
    const errand = this.trialOf(def)?.errand;
    return !errand || player.health === "dead" || (task?.brought ?? 0) > 0 || this.itemsOf(sessionId).some((i) => i.kind === errand.item);
  }

  /**
   * A task that needs several of its errand's item (the furnace's coal): the one in hand is set down at it as it is
   * opened, and is used there (GDD 26.18). How many are at it now, or undefined for a task that never needs more than one.
   * A Wisp brings all it needs.
   */
  private bring(sessionId: string, player: Player, def: TaskStationDef, task: { brought?: number; need?: number }): number | undefined {
    const errand = this.trialOf(def)?.errand;
    if (!errand || !this.severalOf(def)) return undefined;
    const count = this.needOf(def, task);
    if (player.health === "dead") return (task.brought = count);
    const item = this.itemsOf(sessionId).find((i) => i.kind === errand.item);
    if (item && (task.brought ?? 0) < count) {
      this.items.splice(this.items.indexOf(item), 1);
      task.brought = (task.brought ?? 0) + 1;
      const sim = this.sims.get(sessionId);
      if (sim) this.checkHeld(sessionId, sim, player);
      this.sendBag(sessionId);
    }
    return task.brought ?? 0;
  }

  /** Too big for the bag: it hangs from the hand while it is yours (GDD 26.18). Heavy: it slows you too. */
  private static big(kind: string | undefined): boolean {
    const item = kind ? (config.items as Record<string, { hand?: boolean; heavy?: boolean }>)[kind] : undefined;
    return !!(item?.hand || item?.heavy);
  }

  private static heavy(kind: string | undefined): boolean {
    return !!(kind && (config.items as Record<string, { heavy?: boolean }>)[kind]?.heavy);
  }

  /** The big thing in their hand, if they have one. */
  private bigOf(sessionId: string): ItemSim | undefined {
    return this.itemsOf(sessionId).find((i) => HauntedRoom.big(i.kind));
  }

  private itemsOf(sessionId: string): ItemSim[] {
    return this.items.filter((i) => i.owner === sessionId);
  }

  private bagFull(sessionId: string): boolean {
    return this.itemsOf(sessionId).length >= config.bag.slots - config.bag.reserved;
  }

  /** Taking, dropping and giving are for the living, out in the open, in the night. */
  private canUseBag(player: Player | undefined): player is Player {
    return !!player && this.playing && player.health === "alive" && !player.hidingSpot;
  }

  private sendBag(sessionId: string) {
    const sim = this.sims.get(sessionId);
    if (!sim) return;
    const msg: ServerMessages["bag"] = { items: this.itemsOf(sessionId).map((i) => ({ id: i.id, kind: i.kind })), held: sim.held };
    this.clients.find((c) => c.sessionId === sessionId)?.send("bag", msg);
  }

  /** What others would see in their hand, or null if they do not have it. */
  private heldKind(sessionId: string, player: Player, what: string): string | null {
    if (what === "salt") return player.salt > 0 ? what : null;
    if (what === "camera") return player.cameraShots > 0 ? what : null;
    if (what === "relic") return player.relic ? what : null;
    return this.items.find((i) => i.id === what && i.owner === sessionId)?.kind ?? null;
  }

  private hold(sessionId: string, what: string) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (!sim || !player || !this.playing || player.health !== "alive") return;
    if (what !== "" && this.heldKind(sessionId, player, what) === null) return this.sendBag(sessionId);
    // A big thing stays in the hand until it is put down.
    const big = this.bigOf(sessionId);
    if (big && what !== big.id) {
      this.bagRefused(sessionId, "Too big for the bag: put it down first.");
      return this.sendBag(sessionId);
    }
    sim.held = what;
    sim.raised = false;
    this.checkHeld(sessionId, sim, player);
    this.sendBag(sessionId);
  }

  /** The hand empties when its thing is gone, however it went: used up, dropped, given, placed, or its holder downed. */
  private checkHeld(sessionId: string, sim: PlayerSim, player: Player) {
    const kind = sim.held && player.health === "alive" ? this.heldKind(sessionId, player, sim.held) : null;
    player.holding = kind === "camera" && sim.raised ? "cameraUp" : kind ?? "";
    if (kind !== null || !sim.held) return;
    sim.held = "";
    sim.raised = false;
    this.sendBag(sessionId);
  }

  /** The camera in their hand goes to their eye, or down. Only a look. */
  private raise(sessionId: string, up: boolean) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (!sim || !player || !this.canUseBag(player)) return;
    sim.raised = up && sim.held === "camera";
    this.checkHeld(sessionId, sim, player);
  }

  /** Those near enough to see it are told what a hand just did. Only a look: it is already done. */
  private showHand(by: string, m: { move: HandMove["move"]; id: string; kind: HandMove["kind"]; x: number; z: number; heightM?: number }, to = "") {
    const at = this.state.players.get(by);
    if (!at) return;
    const msg: ServerMessages["handMove"] = { by, move: m.move, id: m.id, kind: m.kind, x: m.x, z: m.z, heightM: m.heightM ?? 0, to };
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (p && this.hearingDistance(at, p) <= config.bag.seeM) client.send("handMove", msg);
    }
  }

  private bagRefused(sessionId: string, reason: string) {
    this.clients.find((c) => c.sessionId === sessionId)?.send("bagRefused", { reason } satisfies ServerMessages["bagRefused"]);
  }

  /** E at an item: the nearest in reach, in front or at your feet, and not behind a wall. */
  private pickUpItem(sessionId: string, player: Player, here: { x: number; z: number }): boolean {
    if (!this.canUseBag(player) || this.bagFull(sessionId)) return false;
    const b = config.bag;
    const far = (i: ItemSim) => Math.hypot(i.x - here.x, i.z - here.z);
    const inReach = (i: ItemSim) => {
      const d = far(i);
      if (i.owner || d > b.pickUpM) return false;
      if (d <= b.feetM) return true;
      const off = Math.atan2(here.x - i.x, here.z - i.z) - player.yaw;
      if (Math.abs(Math.atan2(Math.sin(off), Math.cos(off))) > (b.pickUpHalfAngleDeg * Math.PI) / 180) return false;
      return this.physics.lineOfSight(here, i, VOICE_SIGHT_HEIGHT_M);
    };
    const item = this.items.filter(inReach).sort((a, c) => far(a) - far(c))[0];
    if (!item) return false;
    // Something big takes the hand: one at a time, and not with a relic in it.
    if (HauntedRoom.big(item.kind) && (this.bigOf(sessionId) || player.relic)) {
      this.bagRefused(sessionId, "Your hands are full.");
      return true;
    }
    item.owner = sessionId;
    this.showHand(sessionId, { move: "take", ...item });
    const sim = this.sims.get(sessionId);
    if (sim && HauntedRoom.big(item.kind)) {
      sim.held = item.id;
      sim.raised = false;
      this.checkHeld(sessionId, sim, player);
    }
    this.sendBag(sessionId);
    return true;
  }

  private dropItem(sessionId: string, id: string) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    const item = this.items.find((i) => i.id === id && i.owner === sessionId);
    if (!sim || !item || !this.canUseBag(player) || sim.task) return;
    Object.assign(item, { owner: "", x: sim.move.x, z: sim.move.z, heightM: 0, lostSec: 0 });
    this.noises.push({ x: item.x, z: item.z, radiusM: config.bag.dropGhostHearM });
    this.showHand(sessionId, { move: "drop", ...item });
    this.checkHeld(sessionId, sim, player);
    this.sendBag(sessionId);
  }

  private giveItem(sessionId: string, id: string, to: string) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    const friend = this.state.players.get(to);
    const item = this.items.find((i) => i.id === id && i.owner === sessionId);
    if (!sim || !item || to === sessionId || !this.canUseBag(player) || sim.task) return;
    const near = this.canUseBag(friend) && friend.connected && this.hearingDistance(player, friend) <= config.bag.giveM;
    if (!near || !this.physics.lineOfSight(player, friend, VOICE_SIGHT_HEIGHT_M)) return this.bagRefused(sessionId, "Nobody close enough to take it.");
    if (this.bagFull(to)) return this.bagRefused(sessionId, `${friend.name}'s bag is full.`);
    const big = HauntedRoom.big(item.kind);
    if (big && (this.bigOf(to) || friend.relic)) return this.bagRefused(sessionId, `${friend.name}'s hands are full.`);
    item.owner = to;
    this.showHand(sessionId, { move: "give", ...item, x: friend.x, z: friend.z, heightM: 0 }, to);
    this.checkHeld(sessionId, sim, player);
    // Something big goes straight into their hand.
    const theirs = this.sims.get(to);
    if (big && theirs) {
      theirs.held = item.id;
      theirs.raised = false;
      this.checkHeld(to, theirs, friend);
    }
    this.sendBag(sessionId);
    this.sendBag(to);
  }

  /** Downed or voted out: everything fetched falls here, without a sound. */
  private dropAllItems(sessionId: string, at: { x: number; z: number }) {
    const mine = this.itemsOf(sessionId);
    for (const item of mine) Object.assign(item, { owner: "", x: at.x, z: at.z, heightM: 0, lostSec: 0 });
    if (mine.length) this.sendBag(sessionId);
  }

  /** Their owner left the game: the items are back where they first lay. */
  private returnItems(sessionId: string) {
    for (const item of this.itemsOf(sessionId)) Object.assign(item, { owner: "", x: item.homeX, z: item.homeZ, heightM: item.homeHeightM });
  }

  /** A thing left lying goes back where it first lay, once nobody is near enough to see it go (tasks-v2, conflict 12). */
  private returnLost(elapsedSec: number) {
    for (const item of this.items) {
      if (item.owner || (item.x === item.homeX && item.z === item.homeZ && item.heightM === item.homeHeightM)) continue;
      item.lostSec += elapsedSec;
      if (item.lostSec < config.bag.returnSec) continue;
      if ([...this.state.players.values()].some((p) => p.connected && this.hearingDistance(item, p) <= config.bag.seeM)) continue;
      Object.assign(item, { x: item.homeX, z: item.homeZ, heightM: item.homeHeightM, lostSec: 0 });
    }
  }

  /** How the task they work on looks, for friends to see. Only a look: it decides nothing. The fake ones look the same. */
  private taskLook(sessionId: string, m: unknown) {
    const task = this.sims.get(sessionId)?.task;
    const id = task?.kind === "task" ? task.stationId : "";
    const def = this.map.tasks.find((d) => d.id === id);
    if (!id || !def || !this.trialOf(def)) return;
    if (typeof m !== "object" || m === null) return;
    const { lit, open, strikes, heat, burned, sway, wiping, u, v, starts, fog, key, presses, wrongs, notes, note, round, door, fitted, grip, turn, wound, setting, minutes, plugs, held, lift, jack, push, sparks, spark, pulling, pull, calls } = m as Record<string, unknown>;
    const within = (n: unknown, least: number, most: number) => (typeof n === "number" && Number.isFinite(n) ? Math.min(most, Math.max(least, n)) : 0);
    const { lighter, wipe, piano, plugBoard } = config.tasks.hands;
    if (def.minigame === "mirror") {
      const size = wipe.cols * wipe.rows * 2;
      const before = this.taskLooks.get(id);
      const last = before && "fog" in before ? before.fog : "f".repeat(size);
      const left = typeof fog === "string" && fog.length === size && /^[0-9a-f]+$/.test(fog) ? fog : last;
      this.taskLooks.set(id, { by: sessionId, wiping: wiping === true, u: within(u, -1, 1), v: within(v, -1, 1), starts: Math.floor(within(starts, 0, wipe.startsMax)), fog: left });
    } else if (def.minigame === "piano") {
      const count = (n: unknown) => Math.floor(within(n, 0, piano.countMax));
      this.taskLooks.set(id, { by: sessionId, key: within(key, 0, piano.keys - 1), presses: count(presses), wrongs: count(wrongs), notes: count(notes), note: Math.floor(within(note, 0, piano.keys - 1)), round: Math.floor(within(round, 0, piano.rounds)) });
    } else if (def.minigame === "clock") {
      this.taskLooks.set(id, { by: sessionId, door: within(door, 0, 1), fitted: fitted === true, grip: grip === true, turn: ((within(turn, -1e6, 1e6) % 360) + 360) % 360, wound: within(wound, 0, 1), setting: setting === true, minutes: ((within(minutes, -1e6, 1e6) % 720) + 720) % 720 });
    } else if (def.minigame === "switchboard") {
      const one = (n: unknown, count: number) => Math.floor(within(n, -1, count - 1));
      const { cables, jacks, halfU, topV } = plugBoard;
      this.taskLooks.set(id, {
        by: sessionId,
        plugs: Math.floor(within(plugs, 0, 2 ** cables - 1)),
        held: one(held, cables),
        u: within(u, -halfU, halfU),
        v: within(v, -1, topV),
        lift: within(lift, 0, 1),
        jack: one(jack, jacks),
        push: within(push, 0, 1),
        sparks: Math.floor(within(sparks, 0, piano.countMax)),
        spark: one(spark, jacks),
        notes: within(notes, 0, 4),
        pulling: one(pulling, cables),
        pull: within(pull, 0, 1),
        calls: calls === true,
      });
    } else if (def.minigame === "trunk") {
      this.taskLooks.set(id, { by: sessionId, ...this.trunkLook(m as Record<string, unknown>, within) });
    } else if (def.minigame === "roses") {
      this.taskLooks.set(id, { by: sessionId, ...this.rosesLook(m as Record<string, unknown>, within) });
    } else if (def.minigame === "boiler") {
      const brought = this.sims.get(sessionId)?.tasks.find((t) => t.stationId === id)?.brought ?? 0;
      this.taskLooks.set(id, { by: sessionId, ...this.furnaceLook(m as Record<string, unknown>, within, brought) });
    } else if (def.minigame === "fuses") {
      this.taskLooks.set(id, { by: sessionId, ...this.fuseLook(m as Record<string, unknown>, within) });
    } else if (def.minigame === "safe") {
      this.taskLooks.set(id, { by: sessionId, ...this.safeLook(m as Record<string, unknown>, within) });
    } else if (def.minigame === "guest") {
      this.taskLooks.set(id, { by: sessionId, ...this.guestLook(m as Record<string, unknown>, within) });
    } else if (def.minigame === "letter") {
      this.taskLooks.set(id, { by: sessionId, lit: lit === true, open: open === true, strikes: Math.floor(within(strikes, 0, lighter.strikesMax)), heat: within(heat, 0, 1), burned: within(burned, 0, 1), sway: within(sway, -lighter.swayM, lighter.swayM) });
    }
  }

  /** The trunk's look (T13), every number held to what the trunk can show. */
  private trunkLook(r: Record<string, unknown>, within: (n: unknown, least: number, most: number) => number): TrunkLook {
    const { nails, heaveM, burstM, ajarM } = config.tasks.hands.nailTrunk;
    const all = 2 ** nails - 1;
    const count = (n: unknown) => Math.floor(within(n, 0, config.tasks.hands.piano.countMax));
    const one = (n: unknown) => Math.floor(within(n, -1, nails - 1));
    const look: TrunkLook = {
      nails: Math.floor(within(r.nails, 0, all)),
      bent: Math.floor(within(r.bent, 0, all)),
      step: Math.floor(within(r.step, 0, 7)),
      bag: within(r.bag, 0, 1),
      setAt: one(r.setAt),
      setting: within(r.setting, 0, 1),
      pullAt: one(r.pullAt),
      pulling: within(r.pulling, 0, 1),
      press: within(r.press, 0, 1),
      raise: within(r.raise, 0, 1),
      blow: within(r.blow, -1, 1),
      lid: within(r.lid, 0, ajarM + heaveM + burstM),
      hammer: within(r.hammer, 0, 1) >= 0.5 ? 1 : 0,
      paper: within(r.paper, 0, 1) >= 0.5 ? 1 : 0,
      warn: within(r.warn, 0, 1) >= 0.5 ? 1 : 0,
      blows: count(r.blows),
      heaves: count(r.heaves),
      bursts: count(r.bursts),
      bends: count(r.bends),
    };
    for (let i = 0; i < nails; i++) look[`d${i}`] = within(r[`d${i}`], 0, 1);
    return look;
  }

  /** Stepping away from the trunk (NailTrunkLogic.Left): what is set and driven stays, a bent nail is pulled, the hammer goes to the bag. */
  private trunkLeft(look: TrunkLook): Partial<TrunkLook> {
    const { nails, ajarM } = config.tasks.hands.nailTrunk;
    const left: Partial<TrunkLook> = { nails: look.nails & ~look.bent, bent: 0, step: 0, bag: 0, setAt: -1, setting: 0, pullAt: -1, pulling: 0, press: 0, raise: 0, blow: -1, hammer: 0, warn: 0 };
    let home = true;
    for (let i = 0; i < nails; i++) {
      if (look.bent & (1 << i)) left[`d${i}`] = 0;
      else if ((look[`d${i}`] ?? 0) < 1) home = false;
    }
    left.lid = home && look.bent === 0 ? 0 : ajarM;
    return left;
  }

  /** The roses' look (T5), every number held to what the bench can show. */
  private rosesLook(r: Record<string, unknown>, within: (n: unknown, least: number, most: number) => number): RosesLook {
    const { pots, flowPerSec, soakNeed, poolMax } = config.tasks.hands.waterRoses;
    const count = (n: unknown) => Math.floor(within(n, 0, config.tasks.hands.piano.countMax));
    const look: RosesLook = {
      pump: within(r.pump, 0, 1),
      step: Math.floor(within(r.step, 0, 7)),
      bag: within(r.bag, 0, 1),
      place: within(r.place, 0, 1),
      lift: within(r.lift, 0, 1),
      water: within(r.water, 0, 1),
      // The bench is 1.5 m long.
      u: within(r.u, -0.75, 0.75),
      tilt: within(r.tilt, 0, 1),
      flow: within(r.flow, 0, flowPerSec),
      primed: within(r.primed, 0, 1) >= 0.5 ? 1 : 0,
      strokes: count(r.strokes),
      coughs: count(r.coughs),
      spills: count(r.spills),
    };
    for (let i = 0; i < pots; i++) {
      look[`s${i}`] = within(r[`s${i}`], 0, soakNeed);
      look[`p${i}`] = within(r[`p${i}`], 0, poolMax);
    }
    return look;
  }

  /** Stepping away from the roses (WaterRosesLogic.Left): standing water soaks in, the bucket (with its water) goes back to the bag. */
  private rosesLeft(look: RosesLook): Partial<RosesLook> {
    const { pots, soakNeed } = config.tasks.hands.waterRoses;
    const left: Partial<RosesLook> = { pump: 0, bag: 0, place: 0, lift: 0, tilt: 0, flow: 0 };
    let all = true;
    for (let i = 0; i < pots; i++) {
      const soaked = Math.min(soakNeed, (look[`s${i}`] ?? 0) + (look[`p${i}`] ?? 0));
      left[`s${i}`] = soaked;
      left[`p${i}`] = 0;
      if (soaked < soakNeed - 1e-9) all = false;
    }
    // WaterRosesLogic.Step: FromBag 0, ToBag 6.
    left.step = all ? 6 : 0;
    return left;
  }

  /** The furnace's look (T14), every number held to what the furnace can show; no more scuttles than this player has brought. */
  private furnaceLook(r: Record<string, unknown>, within: (n: unknown, least: number, most: number) => number, broughtMost: number): FurnaceLook {
    const { scuttles, coalPerSec, openDeg, regripDeg } = config.tasks.hands.furnace;
    const count = (n: unknown) => Math.floor(within(n, 0, config.tasks.hands.piano.countMax));
    const brought = Math.floor(within(r.brought, 0, Math.min(scuttles, broughtMost)));
    return {
      hatch: within(r.hatch, 0, 1),
      step: Math.floor(within(r.step, 0, 7)),
      brought,
      fed: Math.floor(within(r.fed, 0, brought)),
      set: typeof r.set === "number" ? within(r.set, 0, 1) : 1,
      take: within(r.take, 0, 1),
      tilt: within(r.tilt, 0, 1),
      down: within(r.down, 0, 1),
      coal: within(r.coal, 0, 1),
      flow: within(r.flow, 0, coalPerSec),
      fire: within(r.fire, 0, 1),
      fireTo: within(r.fireTo, 0, 1),
      choke: typeof r.choke === "number" ? within(r.choke, -1, 1) : -1,
      blowback: typeof r.blowback === "number" ? within(r.blowback, -1, 1) : -1,
      wheel: within(r.wheel, 0, openDeg),
      handDeg: within(r.handDeg, -regripDeg, regripDeg),
      regrip: typeof r.regrip === "number" ? within(r.regrip, -1, 1) : -1,
      needle: within(r.needle, 0, 1),
      chokes: count(r.chokes),
      blowbacks: count(r.blowbacks),
      bangs: count(r.bangs),
    };
  }

  /** Stepping away from the furnace (FurnaceLogic.Left): what is burnt stays and the fire burns on; the door and the valve stay
   * as they are; a scuttle in hand is set down with what is left in it (emptied, it counts as burnt). */
  /** The power panel's look (E1), every number held to what the panel can show. */
  private fuseLook(r: Record<string, unknown>, within: (n: unknown, least: number, most: number) => number): FuseLook {
    const { fuses } = config.tasks.hands.fusePanel;
    const flag = (n: unknown) => (within(n, 0, 1) >= 0.5 ? 1 : 0);
    const look: FuseLook = {
      mains: within(r.mains, 0, 1),
      step: Math.floor(within(r.step, 0, 8)),
      blown: Math.floor(within(r.blown, 0, fuses - 1)),
      gone: Math.floor(within(r.gone, 0, 2 ** fuses - 1)),
      at: Math.floor(within(r.at, -1, fuses - 1)),
      stow: within(r.stow, 0, 1),
      insp: within(r.insp, 0, 1),
      bag: within(r.bag, 0, 1),
      back: within(r.back, 0, 1),
      take: within(r.take, 0, 1),
      tray: flag(r.tray),
      push: within(r.push, 0, 1),
      seated: flag(r.seated),
      power: within(r.power, 0, 1),
      arcs: Math.floor(within(r.arcs, 0, config.tasks.hands.piano.countMax)),
    };
    for (let i = 0; i < fuses; i++) look[`f${i}`] = within(r[`f${i}`], 0, 1);
    return look;
  }

  /** Stepping away from the power panel (FusePanelLogic.Left): a burnt fuse in hand goes to the bag, a whole one back in
   * its clips, the new one back to the tray; the lever springs to the nearer end. */
  private fuseLeft(look: FuseLook): Partial<FuseLook> {
    // FusePanelLogic.Step: Stow 0, Ready 1, Inspect 2, ToBag 3, Back 4, Take 5, Fit 6, Power 7, Done 8.
    const { fuses } = config.tasks.hands.fusePanel;
    const left: Partial<FuseLook> = { step: 1, at: -1, stow: 0, insp: 0, bag: 0, back: 0, take: 0, power: 0, mains: look.mains >= 0.5 ? 1 : 0 };
    let gone = look.gone;
    if ((look.step === 2 || look.step === 3) && look.at === look.blown) gone |= 1 << look.blown;
    left.gone = gone;
    if (look.step === 0) left.tray = 1;
    if (look.step === 5 || look.step === 6) left.tray = 1;
    if (!look.seated) left.push = 0;
    for (let i = 0; i < fuses; i++) left[`f${i}`] = gone & (1 << i) ? 1 : 0;
    return left;
  }

  /** The safe's look (E4), every number held to what the safe can show. */
  private safeLook(r: Record<string, unknown>, within: (n: unknown, least: number, most: number) => number): SafeLook {
    const count = (n: unknown) => Math.floor(within(n, 0, config.tasks.hands.piano.countMax));
    return {
      dial: ((within(r.dial, -1e6, 1e6) % 360) + 360) % 360,
      wheels: Math.floor(within(r.wheels, 0, config.tasks.hands.safe.wheels)),
      handle: within(r.handle, 0, 1),
      door: within(r.door, 0, 1),
      step: Math.floor(within(r.step, 0, 2)),
      give: within(r.give, 0, 1),
      ticks: count(r.ticks),
      contacts: count(r.contacts),
      clunks: count(r.clunks),
      spoils: count(r.spoils),
      jams: count(r.jams),
    };
  }

  /** Stepping away from the safe (SafeLogic.Left): the dial and the wheels caught stay; the handle springs back unless
   * the bolts are drawn; the door stays as it is. */
  private safeLeft(look: SafeLook): Partial<SafeLook> {
    // SafeLogic.Step: Dial 0, Door 1, Done 2.
    return { give: 0, handle: look.step >= 1 ? 1 : 0 };
  }

  /** The guest's look (N7), every number held to what a camera can show. */
  private guestLook(r: Record<string, unknown>, within: (n: unknown, least: number, most: number) => number): GuestLook {
    const count = (n: unknown) => Math.floor(within(n, 0, config.tasks.hands.piano.countMax));
    return {
      lens: within(r.lens, 0, 1),
      step: Math.floor(within(r.step, 0, 4)),
      shots: Math.floor(within(r.shots, 0, config.tasks.hands.guest.shots)),
      flashes: count(r.flashes),
      focus: within(r.focus, 0, 1),
      start: count(r.start),
    };
  }

  private furnaceLeft(look: FurnaceLook, scuttles: number): Partial<FurnaceLook> {
    // FurnaceLogic.Step: Open 0, Take 1, Feed 2, Down 3, More 4, Shut 5, Valve 6, Done 7.
    let { fed, coal } = look;
    if ((look.step === 2 || look.step === 3) && coal <= 1e-9) {
      fed = Math.min(look.brought, fed + 1);
      coal = 1;
    }
    const step = look.step === 7 ? 7 : fed >= scuttles ? (look.hatch > 0.02 ? 5 : 6) : look.hatch >= 1 ? (look.brought > fed ? 1 : 4) : 0;
    if (step === 1 && coal <= 0) coal = 1;
    return { step, fed, coal, set: 1, take: 0, tilt: 0, down: 0, flow: 0, choke: -1, blowback: -1, handDeg: 0, regrip: -1 };
  }

  private sendTaskLooks() {
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (!p) continue;
      const list: TaskLook[] = [];
      for (const [stationId, look] of this.taskLooks) {
        const def = this.map.tasks.find((d) => d.id === stationId);
        if (def && this.hearingDistance(def, p) <= config.bag.seeM) list.push({ stationId, ...look });
      }
      client.send("taskLooks", { list } satisfies ServerMessages["taskLooks"]);
    }
  }

  private sendItemsNear() {
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      if (!p) continue;
      const list: ItemNear[] = this.items
        .filter((i) => !i.owner && this.hearingDistance(i, p) <= config.bag.seeM)
        .map(({ id, kind, x, z, heightM }) => ({ id, kind, x, z, heightM }));
      client.send("itemsNear", { list } satisfies ServerMessages["itemsNear"]);
    }
  }

  private closeTask(sessionId: string, reason: ServerMessages["taskClosed"]["reason"]) {
    const sim = this.sims.get(sessionId);
    const player = this.state.players.get(sessionId);
    if (!sim?.task) return;
    const id = sim.task.stationId;
    const msg: ServerMessages["taskClosed"] = { stationId: id, reason };
    const mine = sim.task.kind === "task" ? sim.tasks.find((t) => t.stationId === id) : undefined;
    if (mine) mine.workedSec = sim.task.elapsed;
    const look = this.taskLooks.get(id);
    // Stepping away keeps what is done: a switchboard being cleared at the end stays with every cable home (PlugBoardLogic.Left).
    if (look?.by === sessionId) Object.assign(look, { by: "" }, "mains" in look ? this.fuseLeft(look) : "dial" in look ? this.safeLeft(look) : "lens" in look ? { lens: 0, focus: 0, step: 0 } : "hatch" in look ? this.furnaceLeft(look, mine?.need ?? config.tasks.hands.furnace.scuttles) : "pump" in look ? this.rosesLeft(look) : "nails" in look ? this.trunkLeft(look) : "fog" in look ? { wiping: false } : "presses" in look ? {} : "minutes" in look ? { fitted: false, grip: false, setting: false } : "plugs" in look ? { held: -1, lift: 0, jack: -1, push: 0, notes: 0, pulling: -1, pull: 0, calls: false, ...(look.pulling >= 0 || look.notes >= 3 ? { plugs: 2 ** config.tasks.hands.plugBoard.cables - 1 } : {}) } : { lit: false, open: false, sway: 0 });
    if (reason === "done") this.taskLooks.delete(id);
    sim.task = null;
    if (player && player.action === "task") {
      player.action = "";
      player.actionProgress = 0;
    }
    this.clients.find((c) => c.sessionId === sessionId)?.send("taskClosed", msg);
  }

  // ---------- Items (GDD Section 8) ----------

  /** E near an untouched jar: +1 salt, up to carryMax. Returns true if a jar was taken. */
  private pickUpSalt(player: Player, x: number, z: number): boolean {
    if (player.salt >= config.salt.carryMax) return false;
    for (const jar of this.map.saltJars) {
      const state = this.state.saltJars.get(jar.id);
      if (!state || state.taken || Math.hypot(jar.x - x, jar.z - z) > config.salt.jarRangeM) continue;
      state.taken = true;
      player.salt += 1;
      this.showHand(this.idOf(player), { move: "take", id: jar.id, kind: "salt", x: jar.x, z: jar.z, heightM: config.salt.jarHeightM });
      return true;
    }
    return false;
  }

  /** The 1 s pour finished: the line lands in front of the player, across where they face. */
  private pourSalt(player: Player) {
    if (player.salt <= 0) return;
    player.salt -= 1;
    const def = saltLineInFront(player.x, player.z, player.yaw);
    this.state.saltLines.set(`salt-${++this.saltCounter}`, new SaltLine(def));
  }

  /**
   * Spirit Camera (GDD 8.2 / 15.2): uses a shot, flashes (seen within 15 m, heard by the ghost
   * within 10 m), and records who was in the frame. Photos are shown at the next meeting
   * (Phase 6), which is also when the curse glow decides whether a face shows as a demon.
   */
  private takePhoto(sessionId: string) {
    const player = this.state.players.get(sessionId);
    if (!player || player.health !== "alive" || player.cameraShots <= 0 || !this.playing) return;
    player.cameraShots -= 1;
    const c = config.camera;
    // In the frame, within captureRangeM, and not behind a wall.
    const inFrame = (at: { x: number; z: number }) => {
      const spot = inPhotoFrame(player, at);
      return spot && this.physics.lineOfSight(player, at, VOICE_SIGHT_HEIGHT_M) ? spot : null;
    };

    const subjects: DevelopedPhoto["subjects"] = [];
    this.state.players.forEach((p, id) => {
      // Wisps are invisible to the living, and so to their cameras (GDD 17).
      const spot = id !== sessionId && !p.hidingSpot && p.health !== "dead" ? inFrame(p) : null;
      if (!spot) return;
      // The demon face: a possessed player within their curse glow (GDD 15.2). Decided now, shown later.
      const sim = this.sims.get(id);
      subjects.push({ name: p.name, ...spot, demon: sim?.role === "possessed" && sim.curseLeft > 0 });
    });
    subjects.sort((a, b) => a.frameX - b.frameX);
    const ghostPresent = this.ghost.state !== "asleep" && this.ghost.state !== "gone" && this.ghost.state !== "retreat";
    const ghost = ghostPresent && this.ghost.visible ? inFrame(this.ghost) : null;
    this.photos.push({ photo: { by: player.name, nightTime: this.state.nightTime, subjects, ghost }, developed: false });
    this.record.add({ t: this.state.nightTime, kind: "photo", by: sessionId, caughtPossessed: subjects.some((s) => s.demon) });

    const flash: ServerMessages["flash"] = { x: player.x, z: player.z, by: sessionId };
    for (const client of this.clients) {
      const other = this.state.players.get(client.sessionId);
      if (other && this.hearingDistance(other, player) <= c.flashVisibleM) client.send("flash", flash);
    }
    this.noises.push({ x: player.x, z: player.z, radiusM: c.flashGhostHearM });
    const taken: ServerMessages["photoTaken"] = { shotsLeft: player.cameraShots };
    this.clients.find((cl) => cl.sessionId === sessionId)?.send("photoTaken", taken);
  }

  /**
   * The photos taken since the last meeting develop and are shown to everyone (GDD 15.2). The
   * meeting calls this as it starts; until meetings are built, a debug message does.
   */
  private developPhotos() {
    const fresh = this.photos.filter((p) => !p.developed);
    for (const p of fresh) p.developed = true;
    const msg: ServerMessages["photosDeveloped"] = { photos: fresh.map((p) => p.photo) };
    this.broadcast("photosDeveloped", msg);
  }

  /** The door within reach of a player, nearest first. Never the relic door, which cannot be worked by hand. */
  private nearestDoor(x: number, z: number): string | null {
    let nearest: { id: string; dist: number } | undefined;
    for (const door of this.map.doors) {
      if (door.id === this.map.relicDoor) continue;
      const dist = Math.hypot(door.x - x, door.z - z);
      if (dist <= config.interact.rangeM && (!nearest || dist < nearest.dist)) nearest = { id: door.id, dist };
    }
    return nearest?.id ?? null;
  }

  private toggleNearestDoor(x: number, z: number) {
    const id = this.nearestDoor(x, z);
    if (!id || this.state.doors.get(id)!.locked) return;
    const door = this.map.doors.find((d) => d.id === id)!;
    this.setDoor(door.id, !this.state.doors.get(door.id)!.open);
    // Opening or closing a door can be heard (GDD Section 12.2).
    this.noises.push({ x: door.x, z: door.z, radiusM: config.ghost.hearingM.door });
  }

  private setDoor(id: string, open: boolean) {
    const state = this.state.doors.get(id);
    if (!state || state.open === open) return;
    state.open = open;
    this.physics.setDoorOpen(id, open);
  }

  // ---------- Ghost ----------

  /** Real distance between two places, for sound and sight: through floors when they are on different ones (levels.ts). */
  private hearingDistance(a: { x: number; z: number }, b: { x: number; z: number }): number {
    return worldDistance(this.map, a, b);
  }

  private ghostWorld(): GhostWorld {
    return {
      distance: (a, b) => this.hearingDistance(a, b),
      players: () => {
        const list: GhostTarget[] = [];
        this.state.players.forEach((p, id) => {
          const sim = this.sims.get(id);
          if (!sim) return;
          list.push({
            id,
            x: p.x,
            z: p.z,
            health: p.health as Health,
            hidingSpot: p.hidingSpot || null,
            flashlightOn: p.flashlightOn,
            // Footsteps and breathing this tick, or the voice, whichever carries farther.
            // Carrying a relic makes every sound carry farther (GDD 12.2).
            noiseM: Math.max(sim.noiseM, sim.voiceNoiseM) * (p.relic ? 1 + config.relics.carryHearingBonusPct / 100 : 1),
            immune: sim.immuneLeft > 0,
          });
        });
        return list;
      },
      lineOfSight: (a, b, h) => this.physics.lineOfSight(a, b, h),
      doors: this.map.doors,
      ritualAt: () => (this.state.ritualStarted && this.map.altar ? this.map.altar : null),
      isDoorOpen: (id) => this.state.doors.get(id)?.open ?? true,
      openDoor: (id) => {
        if (id === this.map.relicDoor && this.relicDoorLocked()) return;
        // A slammed door locks players in, not the ghost (GDD 26.13).
        this.unlockDoor(id, false);
        this.setDoor(id, true);
      },
      speedMult: () => (this.state.blackout ? config.ghost.blackoutSpeedMult : 1),
      hidingSpots: this.map.hidingSpots,
      takeNoises: () => this.noises.slice(),
      takeSaltAt: (x, z) => {
        let hit: string | null = null;
        this.state.saltLines.forEach((line, id) => {
          if (!hit && ghostOnSalt(x, z, line)) hit = id;
        });
        if (hit) this.state.saltLines.delete(hit);
        return hit !== null;
      },
      hit: (id) => this.downPlayer(id),
      huntEvent: (phase) => {
        const msg: ServerMessages["hunt"] = { phase };
        this.broadcast("hunt", msg);
      },
    };
  }

  /** Each client learns where the ghost is only while it is within interestRangeM (PRD 10.3). */
  private sendGhostPositions() {
    const g = this.ghost;
    const present = g.state !== "asleep" && g.state !== "gone" && g.state !== "retreat";
    const view: GhostView = { x: g.x, z: g.z, yaw: g.yaw, visible: g.visible };
    for (const client of this.clients) {
      const p = this.state.players.get(client.sessionId);
      const inRange = present && !!p && this.hearingDistance(p, g) <= config.ghost.interestRangeM;
      if (inRange) {
        client.send("ghost", view);
        this.seesGhost.add(client.sessionId);
      } else if (this.seesGhost.has(client.sessionId)) {
        client.send("ghost", null);
        this.seesGhost.delete(client.sessionId);
      }
    }
  }

  private announce(kind: ServerMessages["system"]["kind"], name: string, text: string) {
    const system: ServerMessages["system"] = { kind, name, text };
    this.broadcast("system", system);

    const players: RosterEntry[] = [];
    this.state.players.forEach((p, sessionId) => players.push({ sessionId, name: p.name }));
    const roster: ServerMessages["roster"] = { players };
    this.broadcast("roster", roster);
  }
}
