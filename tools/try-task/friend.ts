// A friend who shows the letter task, over and over, in the real game: joins the room in FRIEND_ROOM as any
// player does and sends what a player's game sends. The test server only (HAUNTED_DEBUG=1).
import { Client } from "@colyseus/sdk";
import { config, ROOM_NAME, SIM_DT } from "@haunted/shared";

const env = process.env;
const lag = Number(env.FRIEND_LAG ?? 0);
const pause = (sec: number) => new Promise((r) => setTimeout(r, sec * 1000));
const room = await new Client(env.FRIEND_SERVER ?? "ws://localhost:2577").joinById(env.FRIEND_ROOM!, { protocol: config.protocol, name: "Friend" });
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
for (;;) {
  room.send("debug", { giveTask: "task-letter" });
  room.send("debug", { teleport: { x: -17.7, z: -0.8 } });
  await pause(0.5);
  if (!state().flashlightOn) send("flashlight");
  const facing = turn(-19.3, -2.3);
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
  await walk(-17.7, -0.8);
  await look(turn(-19.3, -2.3), 0);
  await pause(2);
  note("again");
}
