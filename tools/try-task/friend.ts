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
