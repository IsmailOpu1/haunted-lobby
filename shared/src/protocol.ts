// Names and payloads of messages between client and server.

import { config } from "./config.ts";
import type { EndReason, Team } from "./result.ts";

export const ROOM_NAME = "haunted";

export interface JoinOptions {
  name: string;
  /** config.protocol of the copy that joins; copies older than the check send none. */
  protocol?: number;
}

/** Why a copy with this protocol cannot play on this server, or null if it can. */
export function versionProblem(theirs: unknown): string | null {
  if (theirs === config.protocol) return null;
  return typeof theirs === "number" && theirs > config.protocol
    ? "The game server is older than your copy of the game. Try again later."
    : "Your copy of the game is too old for this server. Download the new version.";
}

export interface RosterEntry {
  sessionId: string;
  name: string;
}

/** Messages the server sends to clients. */
export type Role = "investigator" | "possessed";

export interface ServerMessages {
  /** A line for the lobby log, e.g. "Rafi joined the room". */
  system: { kind: "join" | "leave" | "lobby"; name: string; text: string };
  /** Everyone currently in the room. Sent whenever someone joins or leaves. */
  roster: { players: RosterEntry[] };
  /**
   * Where the ghost is, sent only to players within ghost.interestRangeM (PRD 10.3).
   * null means "out of range or vanished": hide it and stop the flashlight flicker.
   */
  ghost: GhostView | null;
  /** Hunt warning (2 s of silence), hunt start, hunt end (GDD Section 12.1). */
  hunt: { phase: "warning" | "start" | "end" };
  /** The ghost's service bell rang in a room (the Bellboy, GDD 12.5). Everyone hears it, from the room's middle. */
  bellRing: { x: number; z: number };
  /** The match is over (GDD 18): who won, why, and every player's role, now shown to all (GDD 19). */
  /** Every photo of the night is shown on the end screen, developed or not (GDD 19). */
  /** ghost: who the ghost was in life (GDD 26.13), or null on a map without the mystery. */
  /** timeline: each power, meeting and death with its night time "m:ss"; awards: GDD 19, only those earned. */
  matchEnd: {
    winner: Team;
    reason: EndReason;
    roles: { name: string; role: Role }[];
    photos: DevelopedPhoto[];
    ghost: string | null;
    timeline: { time: string; text: string }[];
    awards: { title: string; why: string; names: string[] }[];
  };
  /**
   * How to join the voice room, or disabled when this server has no voice keys. micOptional:
   * a debug server lets you play without a microphone (you still count as talking normally).
   */
  voice: { url: string; token: string; micOptional?: boolean } | { disabled: true };
  /**
   * How loud you hear each speaker right now: [volume 0..1, muffled 1 if through a wall,
   * boost for a quiet mic]. Sent 4 times a second. Speakers not listed are out of range.
   */
  voiceMix: Record<string, [number, number, number]>;
  /** Result of your mic check: your normal level, or why it failed. */
  micCheck: { ok: true; normalDbfs: number } | { ok: false; reason: string };
  /** Your microphone stopped (or came back). While lost, the ghost hears you as talking normally. */
  micLost: { lost: boolean };
  /** A camera flash went off near you (GDD 15.2: visible within 15 m). */
  flash: { x: number; z: number; by: string };
  /** Your photo was taken. It develops by the next meeting; nobody sees it before then. */
  photoTaken: { shotsLeft: number };
  /** The photos taken since the last meeting, shown to everyone as the meeting starts (GDD 15.2). */
  photosDeveloped: { photos: DevelopedPhoto[] };
  /**
   * Your role, sent only to you when the countdown ends (GDD 4.1). partners: the other possessed
   * players' names, if you are possessed and Possessed know each other is on. ghost: who the
   * ghost was in life, told only to the possessed, who know the answer to the mystery (GDD 26.13).
   */
  role: { role: Role; partners: string[]; ghost?: string };
  /**
   * Your powers (possessed only, private, sent statusEverySec): each one's state and seconds of
   * cooldown left, and how long your curse glow lasts (GDD 14.2, 15.2).
   */
  powers: { list: PowerStatus[]; curseLeft: number };
  /** Your power did not work, and why (possessed only). */
  powerRefused: { kind: import("./powers.ts").PowerKind; reason: string };
  /** A whisper close by: someone within whisperM of here just Summoned the ghost (GDD 14.2). */
  powerWhisper: { x: number; z: number };
  /** This player's eyes glow red for a moment in your light (they just Summoned, GDD 14.2). */
  eyeGlow: { id: string };
  /** A door slammed shut and locked (Slam Door, GDD 14.2): louder than a door closing. */
  doorSlam: { x: number; z: number };
  /**
   * A Wisp pushed the Ouija planchette during the Evidence step (GDD 17): onto a living player's
   * name, or null for "I don't know". Everyone sees where it moves, not which Wisp pushed it.
   */
  ouijaMove: { target: string | null };
  /** Your bell ring or body report did not start a meeting, and why (GDD 16.1). */
  meetingRefused: { reason: string };
  /**
   * The vote's result, to everyone (GDD 16.3). votes: who voted for whom (null when voting is
   * anonymous). role: the removed player's role, or null when Reveal role is off or nobody was removed.
   */
  meetingResult: {
    removed: string | null;
    role: Role | null;
    tally: { name: string; votes: number }[];
    skip: number;
    votes: { voter: string; target: string }[] | null;
  };
  /** The host's Start was refused (too few players, or someone not Ready). */
  startRefused: { reason: string };
  /** A lobby request of yours was refused: Ready, a setting, a kick or a rematch (GDD 5). */
  lobbyRefused: { reason: string };
  /** The host removed you from the room (GDD 5). The connection closes right after. */
  kicked: { reason: string };
  /** Test shortcut (debug servers only): the ghost was sent away or brought back. */
  debugGhost: { paused: boolean };
  /** Test shortcut (debug servers only): the relic door was opened without the relics. */
  debugBasement: Record<string, never>;
  /** Your task list (private). Sent on request and whenever it changes. */
  tasks: { list: TaskEntry[] };
  /** Open this task's minigame (you pressed E at its station). */
  /** trial: its new version, still being tried (GDD 26.18). */
  /** brought, need: for a task that may need several of its errand's item, how many are at it now and how many it needs (GDD 26.18). */
  taskOpen: { stationId: string; minigame: import("./map.ts").MinigameKind; title: string; trial?: boolean; brought?: number; need?: number };
  /** Close the minigame: finished, cancelled (you moved, were downed, or quit), or a search found nothing. */
  taskClosed: { stationId: string; reason: "done" | "cancelled" | "empty" };
  /** The place you are searching holds the relic: keep going to take it (GDD 26.5). */
  searchFound: { stationId: string };
  /** Someone near you botched a noisy task: the baby cried or a wrong note rang out. */
  taskNoise: { x: number; z: number; minigame: import("./map.ts").MinigameKind };
  /**
   * Relics near you (sent nearUpdateHz times a second): hidden ones within whisper range, so
   * you can hear them, and dropped ones within sight. Positions are never sent from farther.
   */
  relicsNear: { list: RelicNear[] };
  /** A relic hit the floor near you. */
  relicDrop: { x: number; z: number };
  /**
   * Someone offered a relic on the altar (GDD 26.13), told to everyone. right: it was the ghost's
   * own belonging, and ghost is who it was; a wrong one crumbles and the ghost hunts at once.
   */
  offering: { by: string; relic: string; right: boolean; ghost: string | null };
  /** The fetched items in your bag (private), and what is in your hand (an item's id, "salt", "camera", "relic" or ""). */
  bag: { items: BagItem[]; held: string };
  /** Fetched items lying near you, sent with relicsNear. Positions are never sent from farther. */
  itemsNear: { list: ItemNear[] };
  /** Tasks near you that are, or were, being worked on, as they look (GDD 26.18). Looks only. */
  taskLooks: { list: TaskLook[] };
  /** A hand near you took, dropped or gave something (a fetched item, salt or a relic). Looks only: it is already done. */
  handMove: HandMove;
  /** The server refused to give: why, for the player. */
  bagRefused: { reason: string };
}

/** A fetched item's kind (GDD 26.18): a key of config.items. */
export type ItemKind = keyof (typeof import("./config.ts").config)["items"];

export interface BagItem {
  id: string;
  kind: ItemKind;
}

/** The letter's. lit: their flame burns. open: the lighter's lid. strikes: how often its wheel was struck. heat, burned: 0 to 1. sway: meters sideways. */
export interface LetterLook {
  lit: boolean;
  open: boolean;
  strikes: number;
  heat: number;
  burned: number;
  sway: number;
}

/**
 * The mirror's. wiping: their palm is on the glass, at u across and v up it (-1 to 1 of the hand's reach).
 * starts: how often they started at something. fog: what is left, two hex digits a cell, row by row from the top.
 */
export interface MirrorLook {
  wiping: boolean;
  u: number;
  v: number;
  starts: number;
  fog: string;
}

/**
 * The piano's. key: the key their hand is over, from 0 (between two keys while it moves). presses: how often they
 * pressed one; wrongs: how many of those were sour. notes, note: how many the piano has played by itself, and the last
 * one's key. round: how many tunes are played back (it is that much better in tune).
 */
export interface PianoLook {
  key: number;
  presses: number;
  wrongs: number;
  notes: number;
  note: number;
  round: number;
}

/** by: who works on it now, or "". */
/**
 * The clock's. door: how far the hood's door is open (0 shut, 1 open). fitted: their key is in the winding hole; grip:
 * their fingers are on it (not letting go to take it again). turn: the key's turn, degrees clockwise. wound: how much
 * of the winding is done (0 to 1). setting: their finger is on the minute hand. minutes: the time its hands show,
 * minutes past twelve (0 to 720).
 */
export interface ClockLook {
  door: number;
  fitted: boolean;
  grip: boolean;
  turn: number;
  wound: number;
  setting: boolean;
  minutes: number;
}

/**
 * The switchboard's. plugs: the cables home in their jacks, as bits (cable i is bit i). held: the plug in their hand,
 * or -1; u, v: where it is over the board's face (meters right and up from the board's middle); lift: how far it has come
 * up out of the desk (0 to 1). jack: the jack it is at, or -1; push: how far it is pushed in (0 to 1). sparks: how many
 * sparks so far; spark: the jack of the last. notes: the operator's notes, 0 in the bag rising to 1 at the board, 2 in
 * their clip, 3 to 4 on the way back to the bag. pulling: the cord being pulled out at the end, or -1; pull: how far
 * (0 to 1). calls: the calls are going through.
 */
export interface PlugLook {
  plugs: number;
  held: number;
  u: number;
  v: number;
  lift: number;
  jack: number;
  push: number;
  sparks: number;
  spark: number;
  notes: number;
  pulling: number;
  pull: number;
  calls: boolean;
}

/**
 * The trunk's (T13). nails, bent: the nails set in their marks and bent over, as bits; d0, d1, ...: how far each is
 * driven (0 to 1). step: NailTrunkLogic.Step's number; bag: the trip to the bag (0 to 1); setAt, setting: the nail
 * being set (or -1) and how far; pullAt, pulling: the bent nail being pulled (or -1) and how far. press: their weight
 * on the lid; raise: the hammer raised; blow: a blow coming down (0 to 1, -1: none); lid: how far the lid stands up
 * (metres); hammer: it is in their hand (0 or 1); paper: the twist of nails lies on the lid; warn: a scratch inside
 * now (0 or 1); blows, heaves, bursts, bends: counts.
 */
export interface TrunkLook {
  nails: number;
  bent: number;
  step: number;
  bag: number;
  setAt: number;
  setting: number;
  pullAt: number;
  pulling: number;
  press: number;
  raise: number;
  blow: number;
  lid: number;
  hammer: number;
  paper: number;
  warn: number;
  blows: number;
  heaves: number;
  bursts: number;
  bends: number;
  [driven: `d${number}`]: number;
}

/**
 * The roses' (T5). pump: the lever (0 up, 1 down); step: WaterRosesLogic.Step's number; bag, place, lift: the bag trip,
 * the bucket set under the spout (or back to it), lifted (each 0 to 1); water: in the bucket (0 to 1); u: where along the
 * bench its lip is (metres); tilt: how far it is tipped (0 to 1); flow: how fast it pours now; primed: the pump has
 * caught (0 or 1); strokes, coughs, spills: counts; s0, s1, ...: what each pot has soaked up; p0, p1, ...: the water
 * standing on it.
 */
export interface RosesLook {
  pump: number;
  step: number;
  bag: number;
  place: number;
  lift: number;
  water: number;
  u: number;
  tilt: number;
  flow: number;
  primed: number;
  strokes: number;
  coughs: number;
  spills: number;
  [pot: `${"s" | "p"}${number}`]: number;
}

/**
 * The furnace's (T14). hatch: its door (0 shut, 1 open); step: FurnaceLogic.Step's number; brought, fed: scuttles at it
 * and burnt; set: the one brought being set down from the hand (0 to 1, 1 when not); take, tilt, down: the scuttle taken
 * to the mouth, tipped, set back (each 0 to 1); coal: left in it (0 to 1); flow: how fast it pours now; fire, fireTo: the
 * fire and what it grows to (0 to 1); choke, blowback: under way (0 to 1, or -1); wheel: the valve (degrees); handDeg:
 * the hand's carry on the rim (degrees); regrip: letting go to take it again (0 to 1, or -1); needle: the gauge (0 to 1);
 * chokes, blowbacks, bangs: counts.
 */
export interface FurnaceLook {
  hatch: number;
  step: number;
  brought: number;
  fed: number;
  set: number;
  take: number;
  tilt: number;
  down: number;
  coal: number;
  flow: number;
  fire: number;
  fireTo: number;
  choke: number;
  blowback: number;
  wheel: number;
  handDeg: number;
  regrip: number;
  needle: number;
  chokes: number;
  blowbacks: number;
  bangs: number;
}

/**
 * The power panel's (E1). mains: the main switch's lever (0 down, 1 up and live); step: FusePanelLogic.Step's number;
 * blown: the burnt-out fuse; gone: the fuses taken out, as bits; f0, f1, ...: how far each is drawn (0 to 1); at: the fuse
 * in hand (or -1); stow, insp, bag, back, take: the trips (0 to 1); tray: the new fuse lies in the tray (0 or 1); push: how
 * far it is pushed home; seated: it is home (0 or 1); power: the lights coming up (0 to 1); arcs: a count.
 */
export interface FuseLook {
  mains: number;
  step: number;
  blown: number;
  gone: number;
  at: number;
  stow: number;
  insp: number;
  bag: number;
  back: number;
  take: number;
  tray: number;
  push: number;
  seated: number;
  power: number;
  arcs: number;
  [drawn: `f${number}`]: number;
}

/**
 * The safe's (E4). dial: the dial's turn (degrees, 0 to 360, the number at the mark is dial / (360 / numbers)); wheels:
 * how many wheels are caught; handle: the handle turned (0 to 1); door: the door open (0 to 1); step: SafeLogic.Step's
 * number; give: the dial giving at a gate (0 to 1); ticks, contacts, clunks, spoils, jams: counts.
 */
export interface SafeLook {
  dial: number;
  wheels: number;
  handle: number;
  door: number;
  step: number;
  give: number;
  ticks: number;
  contacts: number;
  clunks: number;
  spoils: number;
  jams: number;
}

/**
 * The guest's (N7). lens: the camera raised to the eye (0 to 1); step: GuestLogic.Step's number; shots: photographs taken;
 * flashes: clicks of the shutter (each a flash); focus: the lens focused (0 to 1); start: they started back (a count).
 * The guest itself is never in it: only the one at the lens sees it.
 */
export interface GuestLook {
  lens: number;
  step: number;
  shots: number;
  flashes: number;
  focus: number;
  start: number;
}

export type TaskLook = { stationId: string; by: string } & (LetterLook | MirrorLook | PianoLook | ClockLook | PlugLook | TrunkLook | RosesLook | FurnaceLook | FuseLook | SafeLook | GuestLook);

/** id: the item's, the jar's or the relic's. x, z, heightM: where it lay or falls. to: who is given it. */
export interface HandMove {
  by: string;
  move: "take" | "drop" | "give";
  id: string;
  kind: ItemKind | "salt" | "relic";
  x: number;
  z: number;
  heightM: number;
  to: string;
}

export interface ItemNear extends BagItem {
  x: number;
  z: number;
  /** How high it lies: 0 on the floor. */
  heightM: number;
}

export interface RelicNear {
  id: string;
  x: number;
  z: number;
  /** Hidden in a spot (spotId set) or lying on the floor. */
  hidden: boolean;
  spotId: string;
}

/** What everyone sees about a relic on Tab (GDD 10). Never where it is. */
export type RelicStatus = "hidden" | "carried" | "dropped" | "placed" | "crumbled";

export interface GhostView {
  x: number;
  z: number;
  yaw: number;
  /** The ghost can be seen only while it hunts. */
  visible: boolean;
}

export type ServerMessageType = keyof ServerMessages;

/** Messages clients send to the server. */
export interface ClientMessages {
  /** One fixed step of movement input (validated with sanitizeInput). */
  input: import("./sim/movement.ts").MoveInput;
  /** Toggle your flashlight. */
  flashlight: undefined;
  /**
   * E pressed (down: true) or released (down: false). The server picks the action:
   * leave a hiding spot, revive a downed teammate, hide, or open/close a door.
   */
  use: { down: boolean };
  /** Start the mic check: the server listens for micCheckSec to learn your normal volume. */
  micCheck: undefined;
  /**
   * Ask for your voice pass (answered with a "voice" message). The client sends this once its
   * message handlers are ready, so the answer can never arrive before it is listening.
   */
  voiceRequest: undefined;
  /** Pour a salt line in front of you (1 s, standing still). */
  pourSalt: undefined;
  /** Send me my task list (answered with "tasks"). Sent once the client is listening. */
  tasksRequest: undefined;
  /** I finished the minigame of the task I started with E. */
  taskDone: { stationId: string };
  /** I closed the minigame without finishing. */
  taskCancel: undefined;
  /** My noisy minigame went wrong (the baby cried, a wrong note). The ghost may hear it. */
  taskNoise: undefined;
  /** How the task you work on looks now, a few times a second (new tasks only). */
  taskLook: LetterLook | MirrorLook | PianoLook;
  /** Drop the relic I carry (G). */
  dropRelic: undefined;
  /** Choose what is in my hand: an item's id, "salt", "camera", "relic", or "" for nothing. */
  hold: { what: string };
  /** I raise the camera in my hand to my eye, or lower it: others see it. */
  raise: { up: boolean };
  /** Drop this item from my bag (G). */
  dropItem: { id: string };
  /** Give this item to a friend beside me (their session id). */
  giveItem: { id: string; to: string };
  /** Send me my bag (answered with "bag"). Sent once the client is listening. */
  bagRequest: undefined;
  /** Take a Spirit Camera photo in the direction you are looking. */
  photo: undefined;
  /** The host starts the night: a countdown, then roles and the intro (GDD 5, 4.1). */
  start: undefined;
  /** Ready or not (GDD 5). Needs a passed mic check. Characters are dealt, not picked (GDD 26.14). */
  ready: { ready: boolean };
  /** Host only, in the lobby: a preset, or some settings changed (GDD 20). */
  settings: { preset: "standard" | "beginner" | "hardcore" } | { change: Partial<import("./settings.ts").MatchSettings> };
  /** Host only, in the lobby: remove a player by session id (GDD 5). */
  kick: { target: string };
  /** Host only, on the end screen: everyone back to the lobby for another night (GDD 19). */
  rematch: undefined;
  /** As a Wisp, float one floor up (1) or down (-1) (GDD 17). */
  wispFloor: { dir: 1 | -1 };
  /** As a Wisp in a meeting's Evidence step: push the planchette to a living player's session id, or OUIJA_UNKNOWN. */
  ouija: { target: string };
  /** Your vote in a meeting: a player's session id, or SKIP (GDD 16.2). */
  vote: { target: string };
  /** Use a power (possessed only). target: the door for Slam Door, the player for Summon. */
  power: { kind: import("./powers.ts").PowerKind; target?: string };
}

/** A Spirit Camera photo as everyone sees it once it develops (GDD 15.2). */
export interface DevelopedPhoto {
  /** The photographer's name, and the night time the photo was taken. */
  by: string;
  nightTime: number;
  /**
   * Who is in it: frameX from -1 (left edge) to 1 (right edge), dist in metres. demon: a possessed
   * player with the curse glow, who shows a demon face.
   */
  subjects: { name: string; frameX: number; dist: number; demon: boolean }[];
  /** The ghost, if it was in the frame: scary, but it tells nothing about roles. */
  ghost: { frameX: number; dist: number } | null;
}

export interface PowerStatus {
  kind: import("./powers.ts").PowerKind;
  /** locked: not yet, or not now. used: Blackout or Taint, all used up. */
  state: "ready" | "cooldown" | "locked" | "used";
  cooldownLeft: number;
}

/**
 * Where the room is (GDD 4.1 and 5): waiting for the host to start, counting down, showing
 * everyone their role, then the night itself.
 */
export type Stage = "waiting" | "countdown" | "intro" | "night";

/** Player health (GDD Section 7). */
export type Health = "alive" | "downed" | "dead";

/** A timed action a player is doing (holding E, pouring salt, or a task minigame). */
export type PlayerAction = "" | "revive" | "hide" | "unhide" | "salt" | "task" | "placeRelic" | "breakDoor" | "fixFuse" | "cleanse" | "ringBell" | "report" | "offer";

/** One of your tasks, as only you see it. The possessed's are fake: doing them moves no bar (GDD 9). */
export interface TaskEntry {
  stationId: string;
  name: string;
  room: string;
  done: boolean;
  /** Its new version, still being tried (GDD 26.18). */
  trial?: boolean;
}
