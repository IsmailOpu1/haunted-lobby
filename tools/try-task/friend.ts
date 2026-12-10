// A friend who shows the letter task, over and over, in the real game: joins the room in FRIEND_ROOM as any
// player does and sends what a player's game sends. The test server only (HAUNTED_DEBUG=1).
import { Client } from "@colyseus/sdk";
import { config, ROOM_NAME, SIM_DT } from "@haunted/shared";

const env = process.env;
// FRIEND_SHOW=hands shows every movement of the hands instead of the letter; FRIEND_ROLE=partner is the one it gives things to.
const partner = env.FRIEND_ROLE === "partner";
const lag = Number(env.FRIEND_LAG ?? 0);
const pause = (sec: number) => new Promise((r) => setTimeout(r, sec * 1000));
const room = await new Client(env.FRIEND_SERVER ?? "ws://localhost:2577").joinById(env.FRIEND_ROOM!, { protocol: config.protocol, name: partner ? "Partner" : "Friend" });
// Late and uneven, as over the internet, but in order.
let last = 0;
const send = (type: string, m?: unknown) => {
  if (!lag) return room.send(type, m);
  last = Math.max(last, Date.now() + lag * (0.5 + Math.random()));
  setTimeout(() => room.send(type, m), last - Date.now());
};
let opened = false;
let done = false;
let item = "";
room.onMessage("*", () => {});
room.onMessage("taskOpen", () => (opened = true));
room.onMessage("taskClosed", (m: { reason: string }) => {
  opened = false;
  done = m.reason === "done";
});
room.onMessage("bag", (m: { items: { id: string; kind: string }[] }) => (item = m.items.find((i) => i.kind === "lighter")?.id ?? ""));
room.onLeave(() => process.exit(0));

const me = { yaw: 0, pitch: 0, forward: 0, run: false, crouch: false };
let seq = 0;
let due = Date.now();
setInterval(() => {
  for (; due <= Date.now(); due += SIM_DT * 1000) send("input", { seq: ++seq, forward: me.forward, right: 0, run: me.run, crouch: me.crouch, yaw: me.yaw, pitch: me.pitch });
}, 10);
const state = () => (room.state as any).players.get(room.sessionId);
const turn = (x: number, z: number) => Math.atan2(-(x - state().x), -(z - state().z));
/** Turns smoothly, as a hand on a mouse does. */
async function look(yaw: number, pitch: number, sec = 0.7) {
  const y0 = me.yaw;
  const p0 = me.pitch;
  const by = Math.atan2(Math.sin(yaw - y0), Math.cos(yaw - y0));
  const start = Date.now();
  for (let t = 0; t < 1; ) {
    await pause(0.016);
    t = Math.min(1, (Date.now() - start) / 1000 / sec);
    const e = t * t * (3 - 2 * t);
    me.yaw = y0 + by * e;
    me.pitch = p0 + (pitch - p0) * e;
  }
}
async function walk(x: number, z: number, run = false) {
  await look(turn(x, z), 0, 0.5);
  me.run = run;
  for (let i = 0; i < 500 && Math.hypot(x - state().x, z - state().z) > 0.25; i++) {
    me.yaw = turn(x, z);
    me.forward = 1;
    await pause(0.016);
  }
  me.forward = 0;
  me.run = false;
}
/** Where the hands are shown: the Library's middle, as the one who watches stands. */
const HERE = { x: -20.5, z: -0.8 };
const WATCHER = { x: -18.7, z: -2.5 };
const BESIDE = { x: -21.1, z: -2.1 };
const DOOR = { x: 192.25, z: 2 };
const debug = (m: unknown) => room.send("debug", m);
const other = () => [...(room.state as any).players.entries()].find(([, p]: any) => p.name === (partner ? "Friend" : "Partner"));

/** Stands beside the friend, and gives back what it is given. */
async function bePartner() {
  if (state().flashlightOn) send("flashlight");
  for (;;) {
    debug({ teleport: BESIDE });
    await pause(0.5);
    await look(turn(HERE.x, HERE.z), 0, 0.5);
    while (!item) await pause(0.1);
    note("was given it");
    await pause(1.5);
    send("hold", { what: item });
    await pause(1.5);
    const to = other();
    if (to && item) send("giveItem", { id: item, to: to[0] });
    note("gave it back");
    for (let i = 0; i < 20 && item; i++) await pause(0.1);
    if (!item) {
      // A flash in the friend's face: they start at it.
      debug({ refill: true });
      await pause(0.6);
      send("hold", { what: "camera" });
      await pause(1);
      send("raise", { up: true });
      await pause(0.8);
      send("photo");
      note("takes a photo of the friend");
      await pause(1);
      send("raise", { up: false });
      await pause(0.5);
      send("hold", { what: "" });
      continue;
    }
    send("dropItem", { id: item });
    await pause(1);
  }
}

async function showHands() {
  const face = turn(WATCHER.x, WATCHER.z) || 0;
  debug({ teleport: HERE });
  await pause(0.6);
  if (!state().flashlightOn) send("flashlight");
  await look(turn(WATCHER.x, WATCHER.z), 0, 0.6);
  await pause(1);
  if (!item) debug({ spawnItem: "lighter" });
  await pause(0.8);
  note("takes the lighter from the floor");
  use();
  await pause(2.2);
  send("hold", { what: item });
  note("takes it out of the bag");
  await pause(1.6);
  send("hold", { what: "" });
  note("puts it in the bag");
  await pause(1.4);
  send("hold", { what: item });
  await pause(1.2);
  const to = other();
  if (to) {
    await look(turn(to[1].x, to[1].z), 0, 0.6);
    note("gives it to the partner");
    if (item) send("giveItem", { id: item, to: to[0] });
    for (let i = 0; i < 80 && (i < 10 || !item); i++) await pause(0.1);
    note(item ? "has it back" : "never had it back");
    await pause(4.6);
    if (item) send("hold", { what: item });
    await pause(1);
    await look(turn(WATCHER.x, WATCHER.z), 0, 0.6);
  }
  note("drops it");
  if (item) send("dropItem", { id: item });
  await pause(2);
  use();
  note("takes it again");
  await pause(2);
  debug({ refill: true });
  await pause(0.4);
  send("hold", { what: "camera" });
  note("takes out the camera");
  await pause(1.5);
  send("raise", { up: true });
  note("raises it");
  await pause(1.6);
  await look(me.yaw, 0.4, 0.6);
  await look(me.yaw, 0, 0.6);
  send("photo");
  note("takes a photo");
  await pause(1.6);
  send("raise", { up: false });
  await pause(1.2);
  send("hold", { what: "salt" });
  note("takes out the salt");
  await pause(1.6);
  await look(me.yaw, -0.3, 0.4);
  send("pourSalt");
  note("pours it");
  await pause(2);
  await look(me.yaw, 0, 0.4);
  debug({ giveRelic: true });
  await pause(0.4);
  send("hold", { what: "relic" });
  note("takes out a relic");
  await pause(1.8);
  send("dropRelic");
  note("drops it");
  await pause(1.6);
  use();
  note("takes the relic");
  await pause(2);
  send("hold", { what: "" });
  await pause(1);
  note("turns on the spot");
  const to2 = face;
  for (const by of [0.5, 1.1, 1.8, 0.6, -0.4, -1.2, 0]) {
    await look(to2 + by, 0, 0.5);
    await pause(0.7);
  }
  if (env.FRIEND_DOOR) {
    debug({ giveRelic: true });
    debug({ teleport: { x: DOOR.x, z: DOOR.z + 1.1 } });
    await pause(1);
    await look(turn(DOOR.x, DOOR.z), 0, 0.5);
    await pause(1);
    send("use", { down: true });
    note("puts a relic in the door");
    await pause(4);
    send("use", { down: false });
    await pause(1);
  }
  note("again");
}

let began = Date.now();
const note = (what: string) => console.log(`${((Date.now() - began) / 1000).toFixed(1)} ${what}${env.FRIEND_DEBUG ? ` at ${state().x.toFixed(2)}, ${state().z.toFixed(2)}, ${state().health}${state().hidingSpot} ${state().action}` : ""}`);

/** The letter in the Library's fireplace, its lower edge (metres). */
const LETTER = { x: -22.0, z: -1, y: 0.68 };
const h = config.tasks.hands.lighter;
let clock = 0;
const sway = () => {
  const t = (clock / h.swayPeriodSec) * Math.PI * 2;
  return h.swayM * (0.7 * Math.sin(t) + 0.3 * Math.sin(t * 2.7 + 1));
};
const aim = (side: number) => {
  const p = state();
  const x = LETTER.x - p.x;
  const z = LETTER.z + side - p.z;
  return { yaw: Math.atan2(-x, -z), pitch: Math.atan2(LETTER.y - config.movement.eyeHeightM, Math.hypot(x, z)) };
};
const use = () => {
  send("use", { down: true });
  send("use", { down: false });
};

async function burn() {
  use();
  for (let i = 0; i < 100 && !opened; i++) await pause(0.05);
  if (!opened) return note("the letter did not open");
  note("at the letter");
  const l = { lit: false, open: false, strikes: 0, heat: 0, burned: 0 };
  const start = clock;
  let sent = 0;
  let before = Date.now();
  let ended = false;
  done = false;
  while (opened) {
    await pause(0.016);
    const dt = (Date.now() - before) / 1000;
    before = Date.now();
    clock += dt;
    const t = clock - start;
    const caught = l.heat >= 1;
    if (!caught) {
      const a = aim(sway());
      const k = Math.min(1, dt * 6);
      me.yaw += Math.atan2(Math.sin(a.yaw - me.yaw), Math.cos(a.yaw - me.yaw)) * k;
      me.pitch += (a.pitch - me.pitch) * k;
    }
    // Opened, struck once too weakly, then lit and held to it until it burns.
    l.open = t > 2.5 && !caught;
    l.strikes = t > 5.5 ? 2 : t > 4 ? 1 : 0;
    l.lit = t > 5.5 && !caught;
    if (l.lit) l.heat = Math.min(1, l.heat + dt / h.catchSec);
    if (caught) l.burned = Math.min(1, l.burned + dt / h.burnSec);
    if (Date.now() - sent > 1000 / h.lookHz) {
      sent = Date.now();
      send("taskLook", { ...l, sway: sway() });
    }
    if (l.burned >= 1 && !ended) {
      ended = true;
      send("taskDone", { stationId: "task-letter" });
    }
    // For testing: knocked down in the middle of it.
    if (env.FRIEND_DOWN && l.heat > 0.4) return room.send("debug", { down: true });
    if (t > 40) {
      send("taskCancel");
      break;
    }
  }
  note(done ? "burned it" : "closed unfinished");
}

let ready = false;
while ((room.state as any)?.stage !== "night") {
  await pause(0.2);
  if ((room.state as any)?.stage === "waiting" && !ready) {
    ready = true;
    room.send("ready", { ready: true });
  }
}
await pause(Number(env.FRIEND_WAIT ?? 3));
began = Date.now();
room.send("debug", { freezeClock: true });
if (partner) await bePartner();
while (env.FRIEND_SHOW === "hands") await showHands();
// FRIEND_SHOW=stand: only stands before the one who watches, facing them.
if (env.FRIEND_SHOW === "stand") {
  debug({ teleport: HERE });
  await pause(1);
  await look(turn(WATCHER.x, WATCHER.z), 0);
  for (;;) await pause(1);
}
// FRIEND_SHOW=walk: only walks to and fro near the one who watches, to hear the steps; crouched every third time.
for (let i = 0; env.FRIEND_SHOW === "walk"; i++) {
  if (i === 0) debug({ teleport: HERE });
  me.crouch = i % 3 === 2;
  note(me.crouch ? "walks crouched" : "walks");
  await walk(BESIDE.x, BESIDE.z);
  await walk(HERE.x, HERE.z);
  await walk(-20.5, 0.8);
  await walk(HERE.x, HERE.z);
  await pause(1.5);
}

/** The mirror in the Bridal Suite, upstairs, and where they stand to show it. */
const MIRROR = { x: 99.3, z: 12, stand: { x: 98.2, z: 12 }, back: { x: 97.6, z: 11.2 }, watcher: { x: 97.7, z: 13.2 } };
const w = config.tasks.hands.wipe;

/** Wipes the fog off as a careful player does, steps away half way and comes back to it, and starts once at what is in the glass. */
async function wipe(fog: number[], path: { i: number }, until: number, startsAt: number) {
  use();
  for (let i = 0; i < 100 && !opened; i++) await pause(0.05);
  if (!opened) return note("the mirror did not open");
  note("at the mirror");
  done = false;
  let u = path.i ? -1 : 0;
  let v = 1;
  let starts = 0;
  let sent = 0;
  let before = Date.now();
  const began = Date.now();
  const look = (wiping: boolean) => send("taskLook", { wiping, u, v, starts, fog: fog.map((f) => Math.round(f * 255).toString(16).padStart(2, "0")).join("") });
  // Across and back, a row lower each time.
  while (opened) {
    await pause(0.016);
    const dt = (Date.now() - before) / 1000;
    before = Date.now();
    const sec = (Date.now() - began) / 1000;
    const wiping = sec > 1.5 && !(sec > 4.5 && sec < 5.2);
    if (wiping && path.i < 6) {
      const side = path.i % 2 ? -1 : 1;
      const goal = 1 - (2 * path.i) / 5;
      const step = dt * w.maxMPerSec * 0.75;
      if (Math.abs(v - goal) > 0.02) v += Math.sign(goal - v) * Math.min(Math.abs(goal - v), step / w.reachYM);
      else if (Math.abs(u - side) > 0.02) u += Math.sign(side - u) * Math.min(Math.abs(side - u), step / w.reachXM);
      else path.i++;
      for (let r = 0; r < w.rows; r++)
        for (let c = 0; c < w.cols; c++) {
          const x = ((c + 0.5) / w.cols - 0.5) * w.widthM - u * w.reachXM;
          const y = (0.5 - (r + 0.5) / w.rows) * w.heightM - v * w.reachYM;
          const in_ = 1 - (x / w.brushXM) ** 2 - (y / w.brushYM) ** 2;
          if (in_ > 0) fog[r * w.cols + c] *= Math.max(0, 1 - Math.min(1, in_ * 3) * step * w.clearPerM);
        }
    }
    if (startsAt && sec > startsAt && !starts) { starts = 1; note("starts"); }
    const over = path.i >= until;
    if (Date.now() - sent > 1000 / w.lookHz) {
      sent = Date.now();
      look(wiping && !over);
    }
    if (over) {
      look(false);
      if (until < 6) { await pause(0.3); send("taskCancel"); break; }
      await pause(0.6);
      send("taskDone", { stationId: "task-mirror" });
      break;
    }
  }
  await pause(0.8);
  note(done ? "wiped it clean" : "left it half wiped");
}

while (env.FRIEND_SHOW === "mirror") {
  room.send("debug", { giveTask: "task-mirror" });
  room.send("debug", { teleport: MIRROR.back });
  await pause(0.6);
  if (!state().flashlightOn) send("flashlight");
  await look(turn(MIRROR.watcher.x, MIRROR.watcher.z), 0);
  await pause(1);
  const fog = Array.from({ length: w.cols * w.rows }, () => 1);
  const path = { i: 0 };
  for (const [until, startsAt] of [[3, 0], [6, 5]]) {
    await walk(MIRROR.stand.x, MIRROR.stand.z);
    await look(turn(MIRROR.x, MIRROR.z), 0, 0.6);
    await wipe(fog, path, until, startsAt);
    await pause(0.5);
    await walk(MIRROR.back.x, MIRROR.back.z);
    await look(turn(MIRROR.watcher.x, MIRROR.watcher.z), 0);
    await pause(2);
  }
  note("again");
}

/** The piano in the Ballroom, its keys along the west wall, and where they stand to show it. */
const PIANO = { x: -22.55, z: -13, stand: { x: -21.35, z: -13 }, back: { x: -20.6, z: -12.3 }, watcher: { x: -20.9, z: -11.9 } };
const far = env.FRIEND_STAND?.split(",").map(Number);
if (far) PIANO.stand = { x: far[0]!, z: far[1]! };
const p = config.tasks.hands.piano;

/** Plays rounds from..to: the piano plays the tune, then the friend does; one wrong key where asked. */
async function play(from: number, to: number, wrongIn: number) {
  use();
  for (let i = 0; i < 100 && !opened; i++) await pause(0.05);
  if (!opened) return note("the piano did not open");
  note("at the piano");
  done = false;
  const tune = [3, 5, 2, 6, 4, 7];
  const l = { key: 3.5, presses: 0, wrongs: 0, notes: 0, note: 0, round: from };
  const tell = () => send("taskLook", { ...l });
  const go = async (key: number, sec: number) => {
    const k0 = l.key;
    const start = Date.now();
    for (let t = 0; t < 1; ) {
      await pause(1 / p.lookHz);
      t = Math.min(1, (Date.now() - start) / 1000 / sec);
      l.key = k0 + (key - k0) * t * t * (3 - 2 * t);
      tell();
    }
  };
  tell();
  await pause(0.6);
  for (let round = from; round < to; round++) {
    const count = p.firstNotes + round;
    for (let tries = round === wrongIn ? 0 : 1; tries < 2; tries++) {
      l.round = round;
      await pause(p.listenPauseSec);
      for (let i = 0; i < count; i++) {
        l.note = tune[i]!;
        l.notes++;
        tell();
        await pause(p.notePlaySec);
      }
      for (let i = 0; i < count; i++) {
        const wrong = tries === 0 && i === 2;
        await go(wrong ? 1 : tune[i]!, 0.45);
        l.presses++;
        if (wrong) l.wrongs++;
        tell();
        if (wrong) send("taskNoise");
        await pause(0.35);
        if (wrong) { note("a wrong key"); await pause(p.wrongPauseSec); break; }
      }
    }
  }
  if (to < p.rounds) send("taskCancel");
  else send("taskDone", { stationId: "task-piano" });
  await pause(0.8);
  note(done ? "played it all" : "left it half played");
}

while (env.FRIEND_SHOW === "piano") {
  room.send("debug", { giveTask: "task-piano" });
  room.send("debug", { teleport: PIANO.back });
  await pause(0.6);
  if (!state().flashlightOn) send("flashlight");
  await look(turn(PIANO.watcher.x, PIANO.watcher.z), 0);
  await pause(1);
  for (const [from, to, wrongIn] of [[0, 2, 1], [2, 3, 9]] as const) {
    await walk(PIANO.stand.x, PIANO.stand.z);
    await look(turn(PIANO.x, PIANO.z), -0.45, 0.6);
    await play(from, to, wrongIn);
    await pause(0.5);
    await walk(PIANO.back.x, PIANO.back.z);
    await look(turn(PIANO.watcher.x, PIANO.watcher.z), 0);
    await pause(2);
  }
  note("again");
}

/** The grandfather clock in the Main Hall (its dial faces north), where they stand at it and where they wait. */
const CLOCK = { x: 0, z: 18.207, stand: { x: -0.12, z: 17.45 }, back: { x: -1.3, z: 16.6 }, watcher: { x: 1.3, z: 16.9 } };
const wc = config.tasks.hands.windClock;
/** The guest book's time this match (Clue.Time: FNV-1a of the room and the station), and where the clock stopped (WindClockLogic.Stopped). */
function clueTime(seed: string, id: string) {
  let h = 0x811c9dc5;
  for (const ch of seed + "/" + id) h = Math.imul(h ^ ch.charCodeAt(0), 0x01000193) >>> 0;
  const m = (h % 144) * 5;
  return m === 0 ? 15 : m;
}
const inTheWay = (m: number) => [((m % 60) * 6), (m / 720) * 360].some((deg) => Math.abs(((((deg - 90) % 360) + 540) % 360) - 180) < wc.keyClearDeg);
function stopped(target: number) {
  let m = (target + 360) % 720;
  for (let i = 0; i < 24 && inTheWay(m); i++) m = (m + wc.stopShiftMin) % 720;
  return m;
}
const target = clueTime(room.roomId, "task-clock");
const c = { door: 0, fitted: false, grip: false, turn: -90, wound: 0, setting: false, minutes: stopped(target) };
const full = wc.turns * 360;

/** Over sec seconds, step(t) for t from 0 to 1, telling the look lookHz times a second. */
async function over(sec: number, step: (t: number) => void) {
  const start = Date.now();
  for (let t = 0; t < 1; ) {
    await pause(1 / wc.lookHz);
    t = Math.min(1, (Date.now() - start) / 1000 / sec);
    step(t);
    send("taskLook", { ...c });
  }
}

/** At the clock: open it if shut, fetch and fit the key, wind up to woundTo (degrees), and, wound, put it away, set the hands and shut it. */
async function wind(woundTo: number) {
  use();
  for (let i = 0; i < 100 && !opened; i++) await pause(0.05);
  if (!opened) return note("the clock did not open");
  note("at the clock");
  done = false;
  send("taskLook", { ...c });
  // The hand reaches the door's edge, then swings it open.
  if (c.door < 1) await over(wc.doorSec, (t) => (c.door = t < 0.35 ? 0 : (t - 0.35) / 0.65));
  if (c.wound < full) {
    await over(wc.bagSec, () => {});
    await over(wc.fitSec, () => (c.fitted = c.grip = true));
    // Half a turn at a time, then the fingers let go and take it again.
    while (c.wound < woundTo) {
      const twist = Math.min(wc.twistDeg - ((c.wound % wc.twistDeg) + wc.twistDeg) % wc.twistDeg, woundTo - c.wound);
      const from = c.wound;
      await over(twist / 150, (t) => { c.wound = from + twist * t; c.turn = -90 + c.wound; });
      if (c.wound >= woundTo) break;
      c.grip = false;
      await over(wc.regripSec, () => {});
      c.grip = true;
    }
    if (c.wound < full) {
      c.fitted = c.grip = false;
      send("taskCancel");
      await pause(0.8);
      return note("left it half wound");
    }
    await over(wc.fitSec, () => {});
    c.fitted = c.grip = false;
    await over(wc.bagSec, () => {});
  }
  // The minute hand pushed round the short way to the time in the book.
  c.setting = true;
  const from = c.minutes, gap = ((target - from + 1080) % 720) - 360;
  await over(Math.abs(gap) / 120 + 0.4, (t) => (c.minutes = (from + gap * t * t * (3 - 2 * t) + 720) % 720));
  c.setting = false;
  await over(wc.shutSec, (t) => (c.door = t < 0.6 ? 1 : 1 - (t - 0.6) / 0.4));
  send("taskDone", { stationId: "task-clock" });
  await pause(0.8);
  note(done ? "wound and set it" : "the clock was not done");
}

while (env.FRIEND_SHOW === "clock") {
  room.send("debug", { giveTask: "task-clock" });
  room.send("debug", { teleport: CLOCK.back });
  Object.assign(c, { door: 0, fitted: false, grip: false, turn: -90, wound: 0, setting: false, minutes: stopped(target) });
  await pause(0.6);
  if (!state().flashlightOn) send("flashlight");
  room.send("debug", { spawnItem: "windingKey" });
  await pause(0.4);
  use();
  await look(turn(CLOCK.watcher.x, CLOCK.watcher.z), 0);
  await pause(1);
  for (const woundTo of [full / 2 + 60, full]) {
    await walk(CLOCK.stand.x, CLOCK.stand.z);
    await look(turn(CLOCK.x, CLOCK.z), 0.15, 0.6);
    await wind(woundTo);
    await pause(0.5);
    await walk(CLOCK.back.x, CLOCK.back.z);
    await look(turn(CLOCK.watcher.x, CLOCK.watcher.z), 0);
    await pause(2);
  }
  note("again");
}

/** The switchboard in Reception (its board faces east), where they stand at it and where they wait. */
const BOARD = { x: -22.6, z: 14, stand: { x: -21.25, z: 14 }, back: { x: -20.4, z: 12.7 }, watcher: { x: -20.6, z: 15.4 } };
const pb = config.tasks.hands.plugBoard;
/** The night's lines (PlugBoardLogic.Lines): which jack each cable goes to, from the room and the station. */
function lines(seed: string, id: string, cables: number, jacks: number) {
  let h = 0x811c9dc5;
  for (const ch of seed + "/" + id + "/lines") h = Math.imul(h ^ ch.charCodeAt(0), 0x01000193) >>> 0;
  if (h === 0) h = 1;
  const next = () => {
    h = (h ^ (h << 13)) >>> 0;
    h = (h ^ (h >>> 17)) >>> 0;
    h = (h ^ (h << 5)) >>> 0;
    return (h % 1000003) / 1000003;
  };
  for (let tries = 0; ; tries++) {
    const o = [...Array(jacks).keys()];
    for (let i = jacks - 1; i > 0; i--) {
      const j = Math.floor(next() * (i + 1));
      [o[i], o[j]] = [o[j]!, o[i]!];
    }
    const order = o.slice(0, cables);
    if (order.some((w, i) => i > 0 && w < order[i - 1]!) || tries > 20) return order;
  }
}
const want = lines(room.roomId, "task-switchboard", pb.cables, pb.jacks);
/** PlugBoardLogic.Jacks and Holes: where each jack and each plug's hole meet the board's face. */
const jackAt = (j: number) => ({ u: ((j % (pb.jacks / 2)) - (pb.jacks / 2 - 1) / 2) * 0.15, v: j < pb.jacks / 2 ? 0.19 : 0.01 });
const holeAt = (i: number) => ({ u: (i - (pb.cables - 1) / 2) * 0.17, v: -0.36 });
const pl = { plugs: 0, held: -1, u: 0, v: 0, lift: 0, jack: -1, push: 0, sparks: 0, spark: -1, notes: 0, pulling: -1, pull: 0, calls: false };

/** Over sec seconds, step(t) for t from 0 to 1, telling the look lookHz times a second. */
async function plugOver(sec: number, step: (t: number) => void) {
  const start = Date.now();
  for (let t = 0; t < 1; ) {
    await pause(1 / pb.lookHz);
    t = Math.min(1, (Date.now() - start) / 1000 / sec);
    step(t);
    send("taskLook", { ...pl });
  }
}

/** Takes plug i up out of the desk and carries it to jack `to`, round the other jacks as the robot does (HandsBot.Plugs). */
async function carry(i: number, to: number) {
  const hole = holeAt(i), jack = jackAt(to);
  Object.assign(pl, { held: i, u: hole.u, v: hole.v, lift: 0, jack: -1, push: 0 });
  await plugOver(pb.liftSec, (t) => (pl.lift = t));
  const side = jack.u + 0.075;
  const way = jack.v > 0.1 ? [{ u: hole.u, v: -0.12 }, { u: side, v: -0.12 }, { u: side, v: 0.1 }, { u: jack.u, v: 0.1 }, jack] : [{ u: hole.u, v: -0.12 }, { u: jack.u, v: -0.12 }, jack];
  for (const w of way) {
    const from = { u: pl.u, v: pl.v }, d = Math.hypot(w.u - from.u, w.v - from.v);
    await plugOver(Math.max(0.12, d / 0.35), (t) => {
      const e = t * t * (3 - 2 * t);
      pl.u = from.u + (w.u - from.u) * e;
      pl.v = from.v + (w.v - from.v) * e;
    });
  }
}

/** At the board: the notes up, the given plugs home (the first to a wrong jack first, if sparkFirst), and, all home, the end. */
async function plugIn(cables: number[], sparkFirst: boolean) {
  use();
  for (let i = 0; i < 100 && !opened; i++) await pause(0.05);
  if (!opened) return note("the switchboard did not open");
  note("at the switchboard");
  done = false;
  Object.assign(pl, { held: -1, lift: 0, jack: -1, push: 0, notes: 0, pulling: -1, pull: 0, calls: false });
  await plugOver(pb.bagSec, (t) => (pl.notes = t));
  await plugOver(pb.clipSec, (t) => (pl.notes = 1 + t));
  pl.notes = 2;
  for (const i of cables) {
    if (sparkFirst && i === cables[0]) {
      const wrong = (want[i]! + 1) % pb.jacks;
      await carry(i, wrong);
      Object.assign(pl, { sparks: pl.sparks + 1, spark: wrong, held: -1, lift: 0 });
      send("taskLook", { ...pl });
      note("sparked");
      await pause(1);
    }
    await carry(i, want[i]!);
    pl.jack = want[i]!;
    await plugOver(pb.seatSec, (t) => (pl.push = t));
    Object.assign(pl, { plugs: pl.plugs | (1 << i), held: -1, lift: 0, jack: -1, push: 0 });
    send("taskLook", { ...pl });
    await pause(0.4);
  }
  if (pl.plugs !== (1 << pb.cables) - 1) {
    send("taskCancel");
    await pause(0.8);
    return note("left it half plugged");
  }
  pl.calls = true;
  await plugOver(pb.callSec, () => {});
  pl.calls = false;
  for (let k = 0; k < pb.cables; k++) {
    pl.pulling = k;
    await plugOver(pb.pullSec, (t) => (pl.pull = t));
    pl.plugs &= ~(1 << k);
    pl.pull = 0;
  }
  pl.pulling = -1;
  await plugOver(pb.bagSec, (t) => (pl.notes = 3 + t));
  send("taskDone", { stationId: "task-switchboard" });
  await pause(0.8);
  note(done ? "put every call through" : "the switchboard was not done");
}

while (env.FRIEND_SHOW === "switchboard") {
  room.send("debug", { giveTask: "task-switchboard" });
  room.send("debug", { teleport: BOARD.back });
  Object.assign(pl, { plugs: 0, sparks: 0, spark: -1 });
  await pause(0.6);
  if (!state().flashlightOn) send("flashlight");
  room.send("debug", { spawnItem: "operatorNotes" });
  await pause(0.4);
  use();
  await look(turn(BOARD.watcher.x, BOARD.watcher.z), 0);
  await pause(1);
  for (const [cables, sparkFirst] of [[[0, 1], true], [[2, 3], false]] as const) {
    await walk(BOARD.stand.x, BOARD.stand.z);
    await look(turn(BOARD.x, BOARD.z), -0.3, 0.6);
    await plugIn([...cables], sparkFirst);
    await pause(0.5);
    await walk(BOARD.back.x, BOARD.back.z);
    await look(turn(BOARD.watcher.x, BOARD.watcher.z), 0);
    await pause(2);
  }
  note("again");
}

// ---------------------------------------------------------------- the batch-one chores (T13, T5, T14): FRIEND_SHOW=trunk, roses, furnace
type Spot = { x: number; z: number };
/** Each chore's station, where they stand at it to work, where they wait, and where the one who watches stands. */
const CHORES: Record<string, { id: string; item: string; at: Spot; stand: Spot; back: Spot; watcher: Spot }> = {
  trunk: { id: "task-trunk", item: "hammerNails", at: { x: 122.53, z: 3.3 }, stand: { x: 121.6, z: 3.3 }, back: { x: 120.8, z: 2.1 }, watcher: { x: 120.6, z: 4.7 } },
  roses: { id: "task-roses", item: "bucket", at: { x: -8.65, z: -6 }, stand: { x: -7.7, z: -6 }, back: { x: -6.9, z: -7.3 }, watcher: { x: -6.8, z: -4.8 } },
  furnace: { id: "task-boiler", item: "coalScuttle", at: { x: 112.2, z: -20 }, stand: { x: 113.15, z: -20 }, back: { x: 114.1, z: -21 }, watcher: { x: 114.3, z: -18.7 } },
  fuses: { id: "task-fuses", item: "fuse", at: { x: 22.55, z: -18.6 }, stand: { x: 22.0, z: -18.6 }, back: { x: 21.1, z: -19.8 }, watcher: { x: 21.0, z: -17.2 } },
  safe: { id: "task-safe", item: "", at: { x: 85.6, z: 11.05 }, stand: { x: 85.65, z: 10.4 }, back: { x: 84.6, z: 9.6 }, watcher: { x: 86.6, z: 10.0 } },
  guest: { id: "task-guest", item: "", at: { x: 83.5, z: -11.35 }, stand: { x: 84.6, z: -10.2 }, back: { x: 85.6, z: -8.6 }, watcher: { x: 86.4, z: -9.0 } },
};
/** Over sec seconds, step(t) for t from 0 to 1, telling the look (about ten times a second). */
async function chore(shown: Record<string, number>, sec: number, step: (t: number) => void) {
  const start = Date.now();
  for (let t = 0; t < 1; ) {
    await pause(0.1);
    t = Math.min(1, (Date.now() - start) / 1000 / sec);
    step(t);
    send("taskLook", { ...shown });
  }
}
const ease = (t: number) => t * t * (3 - 2 * t);
/** Fetches the chore's thing (laid at their feet), walks to it and opens it. */
async function toChore(k: string) {
  const ch = CHORES[k]!;
  if (ch.item) {
    room.send("debug", { spawnItem: ch.item });
    await pause(0.5);
    use();
    await pause(0.8);
  }
  await walk(ch.stand.x, ch.stand.z);
  await look(turn(ch.at.x, ch.at.z), -0.35, 0.6);
  opened = false;
  use();
  for (let i = 0; i < 100 && !opened; i++) await pause(0.05);
  if (!opened) note("it did not open");
  return opened;
}
async function choreBack(k: string) {
  const ch = CHORES[k]!;
  await walk(ch.back.x, ch.back.z);
  await look(turn(ch.watcher.x, ch.watcher.z), 0);
  await pause(2);
}
async function choreStart(k: string) {
  const ch = CHORES[k]!;
  room.send("debug", { giveTask: ch.id });
  room.send("debug", { teleport: ch.back });
  await pause(0.6);
  if (!state().flashlightOn) send("flashlight");
  await look(turn(ch.watcher.x, ch.watcher.z), 0);
  await pause(1);
}

const nt = config.tasks.hands.nailTrunk;
while (env.FRIEND_SHOW === "trunk") {
  await choreStart("trunk");
  if (!(await toChore("trunk"))) continue;
  const t: Record<string, number> = { nails: 0, bent: 0, step: 0, bag: 0, setAt: -1, setting: 0, pullAt: -1, pulling: 0, press: 0, raise: 0, blow: -1, lid: nt.ajarM, hammer: 0, paper: 0, warn: 0, blows: 0, heaves: 0, bursts: 0, bends: 0 };
  for (let i = 0; i < nt.nails; i++) t[`d${i}`] = 0;
  // The paper of nails from the bag onto the lid, each nail set on its mark, then the hammer.
  await chore(t, nt.bagSec, (x) => (t.bag = x));
  t.paper = 1;
  t.step = 1;
  const setNail = async (i: number) => {
    t.setAt = i;
    await chore(t, nt.setSec, (x) => (t.setting = x));
    t.nails = t.nails! | (1 << i);
    t.setting = 0;
    t.setAt = -1;
  };
  for (let i = 0; i < nt.nails; i++) await setNail(i);
  t.step = 2;
  t.bag = 0;
  await chore(t, nt.bagSec, (x) => (t.bag = x));
  t.hammer = 1;
  t.step = 3;
  let bentOne = false;
  for (let i = 0; i < nt.nails; i++) {
    for (let b = 0; b < nt.blows; b++) {
      await chore(t, 0.45, (x) => {
        t.press = Math.min(1, x * 3);
        t.raise = ease(x);
      });
      t.blows = t.blows! + 1;
      await chore(t, nt.blowSec + 0.1, (x) => {
        t.blow = x;
        t.raise = 1 - x;
      });
      t.blow = -1;
      t.raise = 0;
      // The second nail's first blow glances: it bends, is pulled with the claw and set again.
      if (i === 1 && b === 0 && !bentOne) {
        bentOne = true;
        t.bent = t.bent! | (1 << i);
        t.bends = t.bends! + 1;
        await chore(t, 0.6, () => {});
        t.step = 4;
        t.pullAt = i;
        await chore(t, nt.pullSec, (x) => (t.pulling = x));
        t.bent = t.bent! & ~(1 << i);
        t.nails = t.nails! & ~(1 << i);
        t.pullAt = -1;
        t.pulling = 0;
        t.step = 1;
        await setNail(i);
        t.step = 3;
        b = -1;
        continue;
      }
      t[`d${i}`] = (b + 1) / nt.blows;
      await chore(t, 0.3, () => {});
    }
    // A heave between nails: the thing inside pushes the lid up.
    if (i === 0) {
      t.warn = 1;
      await chore(t, nt.warnSec, () => {});
      t.warn = 0;
      t.heaves = t.heaves! + 1;
      await chore(t, nt.heaveSec, (x) => (t.lid = nt.ajarM + nt.heaveM * Math.sin(Math.PI * x)));
    }
  }
  t.lid = 0;
  t.step = 5;
  await chore(t, nt.quietSec, () => {});
  t.step = 6;
  t.bag = 0;
  await chore(t, nt.bagSec, (x) => (t.bag = x));
  t.hammer = 0;
  send("taskDone", { stationId: "task-trunk" });
  await pause(0.8);
  note(done ? "nailed it shut" : "the trunk was not done");
  await choreBack("trunk");
}

const wr = config.tasks.hands.waterRoses;
while (env.FRIEND_SHOW === "roses") {
  await choreStart("roses");
  if (!(await toChore("roses"))) continue;
  const r: Record<string, number> = { pump: 0, step: 0, bag: 0, place: 0, lift: 0, water: 0, u: -0.17, tilt: 0, flow: 0, primed: 0, strokes: 0, coughs: 0, spills: 0 };
  for (let i = 0; i < wr.pots; i++) {
    r[`s${i}`] = 0;
    r[`p${i}`] = 0;
  }
  const pots = [-0.14, 0.17, 0.48];
  // Up from their side, under the spout, the bail laid down and the lever taken.
  await chore(r, wr.sideSec, (x) => (r.bag = x));
  r.step = 1;
  await chore(r, wr.placeSec, (x) => (r.place = x));
  r.step = 2;
  // A stroke about a second: two coughs, then a gush each stroke.
  while (r.water! < wr.fullAt) {
    await chore(r, 0.6, (x) => (r.pump = ease(x)));
    if (r.strokes! < wr.primeStrokes) r.coughs = r.coughs! + 1;
    else {
      r.primed = 1;
      r.water = Math.min(1, r.water! + wr.perStroke);
    }
    r.strokes = r.strokes! + 1;
    await chore(r, 0.5, (x) => (r.pump = 1 - ease(x)));
  }
  r.step = 3;
  await chore(r, wr.liftSec, (x) => (r.lift = x));
  r.step = 4;
  for (let i = 0; i < wr.pots; i++) {
    const from = r.u!, to = pots[i]! - 0.03;
    await chore(r, Math.abs(to - from) / 0.2 + 0.3, (x) => (r.u = from + (to - from) * ease(x)));
    await chore(r, 0.8, (x) => (r.tilt = 0.55 * ease(x)));
    // The right button held: the gentle pour, as fast as the soil drinks.
    r.flow = wr.pourPerSec;
    const water = r.water!;
    await chore(r, wr.soakNeed / wr.pourPerSec, (x) => {
      r.water = Math.max(0, water - wr.soakNeed * x);
      r[`s${i}`] = wr.soakNeed * x;
    });
    r[`s${i}`] = wr.soakNeed;
    r.flow = 0;
    await chore(r, 0.6, (x) => (r.tilt = 0.55 * (1 - ease(x))));
  }
  r.step = 6;
  r.bag = 0;
  await chore(r, wr.sideSec, (x) => (r.bag = x));
  send("taskDone", { stationId: "task-roses" });
  await pause(0.8);
  note(done ? "watered the roses" : "the roses were not done");
  await choreBack("roses");
}

const fc = config.tasks.hands.furnace;
let furnaceRounds = 0;
while (env.FRIEND_SHOW === "furnace") {
  // One scuttle needed one round, two the next (the server rolls it in a real night).
  const need = 1 + (furnaceRounds++ % 2);
  room.send("debug", { errandNeed: need });
  await choreStart("furnace");
  if (!(await toChore("furnace"))) continue;
  const f: Record<string, number> = { hatch: 0, step: 0, brought: 1, fed: 0, set: 0, take: 0, tilt: 0, down: 0, coal: 1, flow: 0, fire: fc.startFire, fireTo: fc.startFire, choke: -1, blowback: -1, wheel: 0, handDeg: 0, regrip: -1, needle: fc.startPressure, chokes: 0, blowbacks: 0, bangs: 0 };
  /** The fire grows toward what is fed, and once all are burnt the needle follows the fire less the valve. */
  const burn = (dt: number) => {
    f.fire = f.fire! + Math.sign(f.fireTo! - f.fire!) * Math.min(Math.abs(f.fireTo! - f.fire!), dt / fc.fireSec);
    if (f.fed! >= need) {
      const settle = f.fire! * (1 - Math.min(1, f.wheel! / fc.openDeg) * fc.ventShare);
      f.needle = f.needle! + (settle - f.needle!) * Math.min(1, dt / fc.pressureSec);
    }
  };
  const go = (sec: number, step: (t: number) => void) =>
    chore(f, sec, (t) => {
      step(t);
      burn(0.1);
    });
  const feed = async (choke: boolean) => {
    f.step = 1;
    f.take = 0;
    await go(fc.takeSec, (x) => (f.take = x));
    f.step = 2;
    await go(1.4, (x) => (f.tilt = (choke ? 0.95 : 0.7) * ease(x)));
    let choked = false;
    await go(choke ? 4 : 5, (x) => {
      f.flow = choke && x < 0.3 ? fc.coalPerSec * 0.9 : fc.coalPerSec * 0.18;
      f.coal = Math.max(0, 1 - x);
      f.fireTo = Math.min(1, fc.startFire + (f.fed! + 1 - f.coal!) / need);
      if (choke && !choked && x > 0.12) {
        choked = true;
        f.choke = 0;
        f.chokes = f.chokes! + 1;
        f.fire = Math.max(0, f.fire! - fc.chokeLoss);
      }
      if (f.choke! >= 0) f.choke = f.choke! + 0.1 / 1.6 >= 1 ? -1 : f.choke! + 0.1 / 1.6;
      if (choke && x > 0.3) f.tilt = Math.max(0.7, f.tilt! - 0.02);
    });
    f.flow = 0;
    f.choke = -1;
    const tilted = f.tilt!;
    await go(0.6, (x) => (f.tilt = tilted * (1 - x)));
    f.step = 3;
    await go(fc.setSec, (x) => (f.down = x));
    f.fed = f.fed! + 1;
    f.coal = 1;
    f.down = 0;
  };
  // The scuttle set down from their hand; the door pulled open, swinging on by itself; the banked fire blows back.
  await go(1.1, (x) => (f.set = x));
  f.set = 1;
  await go(1.2, (x) => (f.hatch = fc.doorFreeAt * ease(x)));
  await go((1 - fc.doorFreeAt) / fc.doorSwingPerSec, (x) => (f.hatch = fc.doorFreeAt + (1 - fc.doorFreeAt) * x));
  f.blowback = 0;
  f.blowbacks = 1;
  await go(0.9, (x) => (f.blowback = x));
  f.blowback = -1;
  await feed(false);
  if (need > 1) {
    // Out for the other scuttle, the door left open.
    f.step = 4;
    send("taskLook", { ...f });
    await pause(0.5);
    send("taskCancel");
    await pause(0.6);
    await walk(CHORES.furnace!.back.x, CHORES.furnace!.back.z);
    await pause(1);
    if (!(await toChore("furnace"))) continue;
    f.brought = 2;
    f.set = 0;
    await go(1.1, (x) => (f.set = x));
    f.set = 1;
    await feed(true);
  }
  // All burnt: the door pushed shut, and the wheel turned hand over hand until the needle sits in the green.
  f.step = 5;
  await go(1.6, (x) => (f.hatch = 1 - ease(x)));
  f.step = 6;
  await go(1.5, () => {});
  const still = ((1 - (fc.safeMin + fc.safeMax) / 2) / fc.ventShare) * fc.openDeg;
  while (f.wheel! < still - 1) {
    const from = f.wheel!, turnBy = Math.min(fc.regripDeg, still - from);
    await go(turnBy / 70, (x) => {
      f.wheel = from + turnBy * x;
      f.handDeg = turnBy * x;
    });
    f.handDeg = 0;
    f.regrip = 0;
    await go(fc.regripSec, (x) => (f.regrip = x));
    f.regrip = -1;
  }
  let held = 0;
  for (let i = 0; i < 400 && held < fc.holdSec + 0.5; i++) {
    await go(0.1, () => {});
    held = f.needle! >= fc.safeMin && f.needle! <= fc.safeMax ? held + 0.1 : 0;
  }
  f.step = 7;
  send("taskLook", { ...f });
  send("taskDone", { stationId: "task-boiler" });
  await pause(0.8);
  note(done ? "fed the furnace and settled the boiler" : "the furnace was not done");
  await choreBack("furnace");
}

// ---------------------------------------------------------------- the batch-two tasks (E1): FRIEND_SHOW=fuses
const fp = config.tasks.hands.fusePanel;
let fuseRounds = 0;
while (env.FRIEND_SHOW === "fuses") {
  // Every other round they forget the lever and a fuse arcs in their fingers.
  const careless = fuseRounds++ % 2 === 1;
  await choreStart("fuses");
  if (!(await toChore("fuses"))) continue;
  const blown = fuseRounds % fp.fuses;
  const whole = (blown + 1) % fp.fuses;
  const f: Record<string, number> = { mains: 1, step: 0, blown, gone: 0, at: -1, stow: 0, insp: 0, bag: 0, back: 0, take: 0, tray: 0, push: 0, seated: 0, power: 0, arcs: 0 };
  for (let i = 0; i < fp.fuses; i++) f[`f${i}`] = 0;
  // The new fuse from their bag into the tray.
  await chore(f, fp.stowSec, (x) => (f.stow = x));
  f.stow = 0;
  f.tray = 1;
  f.step = 1;
  await chore(f, 0.8, () => {});
  if (careless) {
    // A fuse drawn with the power on: it arcs at arcAt, the hand starts back and it snaps home.
    f.at = whole;
    await chore(f, 0.9, (x) => (f[`f${whole}`] = fp.arcAt * x));
    f[`f${whole}`] = 0;
    f.at = -1;
    f.arcs = f.arcs! + 1;
    await chore(f, 1.6, () => {});
  }
  // The lever pulled down.
  await chore(f, 1.4, (x) => (f.mains = 1 - ease(x)));
  f.mains = 0;
  await chore(f, 0.5, () => {});
  // A whole one drawn, looked at and put back; then the burnt one drawn, looked at and bagged.
  const draw = async (k: number) => {
    f.at = k;
    await chore(f, 1.6, (x) => (f[`f${k}`] = ease(x)));
    f.step = 2;
    await chore(f, fp.inspectSec, (x) => (f.insp = x));
    f.insp = 0;
  };
  await draw(whole);
  f.step = 4;
  await chore(f, fp.backSec, (x) => {
    f.back = x;
    f[`f${whole}`] = 1 - x;
  });
  f.back = 0;
  f[`f${whole}`] = 0;
  f.at = -1;
  f.step = 1;
  await chore(f, 0.5, () => {});
  await draw(blown);
  f.step = 3;
  await chore(f, fp.bagSec, (x) => (f.bag = x));
  f.bag = 0;
  f.gone = 1 << blown;
  f[`f${blown}`] = 1;
  f.at = -1;
  f.step = 1;
  await chore(f, 0.6, () => {});
  // The new fuse from the tray to the empty clips, and pushed home.
  f.step = 5;
  f.tray = 0;
  await chore(f, fp.takeSec, (x) => (f.take = x));
  f.take = 0;
  f.at = blown;
  f.step = 6;
  await chore(f, 2.2, (x) => (f.push = ease(x)));
  f.push = 0;
  f.seated = 1;
  f.gone = 0;
  f[`f${blown}`] = 0;
  f.at = -1;
  f.step = 1;
  await chore(f, 0.6, () => {});
  // The lever put up, and the lights come up.
  await chore(f, 1.3, (x) => (f.mains = ease(x)));
  f.mains = 1;
  f.step = 7;
  await chore(f, fp.onSec, (x) => (f.power = x));
  f.step = 8;
  f.power = 1;
  send("taskLook", { ...f });
  send("taskDone", { stationId: "task-fuses" });
  await pause(0.8);
  note(done ? "put the power back on" : "the panel was not done");
  await choreBack("fuses");
}

// ---------------------------------------------------------------- E4: FRIEND_SHOW=safe
const sf = config.tasks.hands.safe;
let safeRounds = 0;
while (env.FRIEND_SHOW === "safe") {
  // Every other round they turn past a number (the wheels fall loose) and try the handle off the code (it jams).
  const careless = safeRounds++ % 2 === 1;
  await choreStart("safe");
  if (!(await toChore("safe"))) continue;
  const stepDeg = 360 / sf.numbers;
  const code = [7 + (safeRounds % 5), 23, 34 - (safeRounds % 3)];
  const s: Record<string, number> = { dial: 0, wheels: 0, handle: 0, door: 0, step: 0, give: 0, ticks: 0, contacts: 0, clunks: 0, spoils: 0, jams: 0 };
  let angle = 0;
  // The dial turned to an angle at a careful pace: a tick each number, a double click at a gate.
  const dialTo = async (to: number) => {
    const from = angle;
    await chore(s, Math.max(0.8, Math.abs(to - from) / 70), (x) => {
      const was = angle;
      angle = from + (to - from) * ease(x);
      s.ticks! += Math.abs(Math.round(angle / stepDeg) - Math.round(was / stepDeg));
      s.dial = ((angle % 360) + 360) % 360;
    });
    s.contacts! += 1;
    s.give = 1;
    send("taskLook", { ...s });
    await chore(s, 0.5, (x) => (s.give = 1 - x));
  };
  const right = (n: number) => { let t = n * stepDeg; while (t < angle + 3) t += 360; return t; };
  const left = (n: number) => { let t = n * stepDeg; while (t > angle - 3) t -= 360; return t; };
  const caught = async () => { s.wheels! += 1; s.clunks! += 1; await chore(s, 0.5, () => {}); };
  await chore(s, 0.8, () => {});
  if (careless) {
    await dialTo(right(code[0]!));
    await dialTo(left(code[1]!) - 25);
    await caught();
    s.wheels = 0;
    s.clunks! -= 1;
    s.spoils! += 1;
    await chore(s, 1, () => {});
    await dialTo(right(code[0]!));
    await dialTo(left(code[1]!));
    await caught();
    await dialTo(right(code[2]!) + 20);
    await caught();
    // The handle tried off the code: it jams and the wheels fall loose.
    await chore(s, 0.6, (x) => (s.handle = sf.jamAt * ease(x)));
    s.jams! += 1;
    s.wheels = 0;
    await chore(s, 0.8, (x) => (s.handle = sf.jamAt * (1 - x)));
    s.handle = 0;
    await chore(s, 1, () => {});
  }
  await dialTo(right(code[0]!));
  await dialTo(left(code[1]!));
  await caught();
  await dialTo(right(code[2]!));
  await caught();
  // The handle down: the bolts draw; the door pulled till it swings open by its own weight.
  await chore(s, 1.2, (x) => (s.handle = ease(x)));
  s.handle = 1;
  s.step = 1;
  await chore(s, 1.4, (x) => (s.door = sf.doorFreeAt * ease(x)));
  await chore(s, 1.6, (x) => (s.door = sf.doorFreeAt + (1 - sf.doorFreeAt) * ease(x)));
  s.door = 1;
  s.step = 2;
  send("taskLook", { ...s });
  send("taskDone", { stationId: "task-safe" });
  await pause(0.8);
  note(done ? "opened the safe" : "the safe was not done");
  await choreBack("safe");
}

// ---------------------------------------------------------------- N7: FRIEND_SHOW=guest
// The guest's spots in Guest Room 3 (maps/hotel task-guest trial.spots): they turn to one, hold still, and the flash goes off.
const gu = config.tasks.hands.guest;
const GUEST_SPOTS = [{ x: 86.6, z: -12.95 }, { x: 83.5, z: -11.35 }, { x: 81, z: -12.25 }, { x: 81.45, z: -9.6 }, { x: 83.4, z: -7.65 }, { x: 87.95, z: -11.6 }];
let guestRounds = 0;
while (env.FRIEND_SHOW === "guest") {
  // Every other round one flash goes off too soon, at nothing.
  const careless = guestRounds++ % 2 === 1;
  await choreStart("guest");
  if (!(await toChore("guest"))) continue;
  const s: Record<string, number> = { lens: 0, step: 0, shots: 0, flashes: 0, focus: 0, start: 0 };
  await chore(s, gu.raiseSec, (x) => (s.lens = x));
  s.step = 1;
  const flash = async () => { s.flashes! += 1; send("taskLook", { ...s }); await chore(s, gu.flashSec, () => {}); };
  for (let i = 0; i < gu.shots; i++) {
    const at = GUEST_SPOTS[(guestRounds * 2 + i * 3) % GUEST_SPOTS.length]!;
    await look(turn(at.x, at.z), -0.05, 1.2);
    if (careless && i === 0) { await flash(); await pause(0.6); }
    await chore(s, gu.focusSec + 0.3, (x) => (s.focus = x));
    s.shots! += 1;
    s.focus = 0;
    await flash();
    s.step = i + 1 < gu.shots ? 2 : 3;
    send("taskLook", { ...s });
    await pause(gu.goneSec);
    s.step = 1;
  }
  s.step = 3;
  await chore(s, gu.lowerSec, (x) => (s.lens = 1 - x));
  s.step = 4;
  send("taskLook", { ...s });
  send("taskDone", { stationId: "task-guest" });
  await pause(0.8);
  note("photographed the guest");
  await choreBack("guest");
}

for (;;) {
  room.send("debug", { giveTask: "task-letter" });
  room.send("debug", { teleport: { x: -20.5, z: -0.8 } });
  await pause(0.5);
  if (!state().flashlightOn) send("flashlight");
  const facing = turn(-18.7, -2.5);
  await look(facing, 0);
  note("torch");
  await look(facing, 0.9, 1);
  await pause(0.6);
  await look(facing, -0.9, 1.4);
  await pause(0.6);
  await look(facing, 0, 0.8);
  send("flashlight");
  await pause(1.2);
  send("flashlight");
  await pause(1);
  if (!item) {
    room.send("debug", { spawnItem: "lighter" });
    await pause(0.6);
    use();
    for (let i = 0; i < 40 && !item; i++) await pause(0.05);
  }
  send("hold", { what: item });
  note("took out the lighter " + item);
  await pause(1.5);
  await walk(-21.15, -1);
  const a = aim(0);
  await look(a.yaw, a.pitch);
  await burn();
  await look(me.yaw, 0.1, 1);
  await pause(1.5);
  send("hold", { what: "" });
  note("put it away");
  await pause(1.5);
  await walk(-20.5, -0.8);
  await look(turn(-18.7, -2.5), 0);
  await pause(2);
  note("again");
}
