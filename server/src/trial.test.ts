import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { Client, type Room } from "@colyseus/sdk";
import { matchMaker } from "colyseus";
import { config, ROOM_NAME, type ServerMessages } from "@haunted/shared";
import { marrowHotelGreybox as map } from "@haunted/maps";
import { createGameServer } from "./app.ts";
import { NavMap } from "./sim/navmap.ts";

// New tasks being tried (GDD 26.18): only in a room made for it, never in a real night.

const PORT = 2591;
const gameServer = createGameServer();
const endpoint = `ws://localhost:${PORT}`;
const pause = (ms: number) => new Promise((r) => setTimeout(r, ms));
const letter = map.tasks.find((t) => t.id === "task-letter")!;
const trial = letter.trial!.errand!;
const mirror = map.tasks.find((t) => t.id === "task-mirror")!;
const piano = map.tasks.find((t) => t.id === "task-piano")!;
const clock = map.tasks.find((t) => t.id === "task-clock")!;
const switchboard = map.tasks.find((t) => t.id === "task-switchboard")!;
const roses = map.tasks.find((t) => t.id === "task-roses")!;
const boiler = map.tasks.find((t) => t.id === "task-boiler")!;
const errands = map.tasks.filter((t) => t.trial?.errand);
const fuses = map.tasks.find((t) => t.id === "task-fuses")!;
const safe = map.tasks.find((t) => t.id === "task-safe")!;
const guest = map.tasks.find((t) => t.id === "task-guest")!;
const fogged = (hex: string) => hex.repeat(config.tasks.hands.wipe.cols * config.tasks.hands.wipe.rows);

beforeAll(async () => {
  await gameServer.listen(PORT);
});
afterAll(async () => {
  await gameServer.gracefullyShutdown(false);
});

async function waitFor(check: () => boolean, timeoutMs = 2000) {
  const start = Date.now();
  while (!check()) {
    if (Date.now() - start > timeoutMs) throw new Error("Timed out waiting for condition");
    await pause(20);
  }
}

interface Seat {
  room: Room;
  id: string;
  opened: ServerMessages["taskOpen"][];
  closed: ServerMessages["taskClosed"][];
  refused: ServerMessages["bagRefused"][];
}

/** A quiet night where everyone has only this one task, the letter to burn if none is said. */
async function night(count: number, opts: { trialTasks?: boolean; giveLate?: boolean; possessed?: boolean; task?: string; need?: number } = {}) {
  const first = await new Client(endpoint).create(ROOM_NAME, { protocol: config.protocol, name: "P0" });
  const rooms = [first];
  for (let i = 1; i < count; i++) rooms.push(await new Client(endpoint).joinById(first.roomId, { protocol: config.protocol, name: `P${i}` }));
  const seats = rooms.map((room): Seat => {
    const s: Seat = { room, id: room.sessionId, opened: [], closed: [], refused: [] };
    room.onMessage("*", () => {});
    room.onMessage("taskOpen", (m: ServerMessages["taskOpen"]) => s.opened.push(m));
    room.onMessage("taskClosed", (m: ServerMessages["taskClosed"]) => s.closed.push(m));
    room.onMessage("bagRefused", (m: ServerMessages["bagRefused"]) => s.refused.push(m));
    return s;
  });
  const server = matchMaker.getLocalRoomById(first.roomId) as any;
  const sim = (s: Seat) => server.sims.get(s.id);
  const player = (s: Seat) => server.state.players.get(s.id);
  const start = async () => {
    for (const s of seats) sim(s).tasks = opts.giveLate ? [] : [{ stationId: opts.task ?? letter.id, done: false, ...(opts.need ? { need: opts.need } : {}) }];
    first.send("debug", { startNow: true });
    await waitFor(() => server.state.stage === "night");
  };
  first.send("debug", { mystery: false });
  first.send("debug", { toggleGhost: true });
  if (opts.trialTasks) first.send("debug", { trialTasks: true });
  if (opts.possessed) first.send("debug", { possessed: true });
  await pause(100);
  await start();
  const put = (s: Seat, at: { x: number; z: number }) => server.placePlayer(sim(s), player(s), { x: at.x, z: at.z });
  const press = (s: Seat) => {
    s.room.send("use", { down: true });
    s.room.send("use", { down: false });
  };
  const leave = () => Promise.all(rooms.filter((r) => r.connection.isOpen).map((r) => r.leave()));
  return { seats, server, sim, player, put, press, start, leave };
}

describe("a task being tried (GDD 26.18)", () => {
  it("is not in a real night: no lighter lies about and the letter opens as it always did", async () => {
    const { seats, server, put, press, leave } = await night(1);
    const a = seats[0]!;
    expect(server.items).toHaveLength(0);
    put(a, letter);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toEqual({ stationId: letter.id, minigame: "letter", title: letter.name });
    await leave();
  }, 20000);

  it("cannot be turned on once the night has begun", async () => {
    const { seats, server, leave } = await night(1);
    seats[0]!.room.send("debug", { trialTasks: true, giveTask: letter.id });
    await pause(150);
    expect(server.items).toHaveLength(0);
    await leave();
  }, 20000);

  it("needs its lighter: without it E says so and does nothing else; with it the task opens and ends", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true });
    const a = seats[0]!;
    expect(server.items).toHaveLength(1);
    const lighter = server.items[0];
    expect(trial.places).toContainEqual({ x: lighter.x, z: lighter.z, heightM: lighter.heightM });
    put(a, letter);
    // Had the same E gone on, it would have looked for a hiding place, then a door.
    let wentOn = false;
    const look = server.nearestFreeHidingSpot;
    server.nearestFreeHidingSpot = () => void (wentOn = true);
    press(a);
    await waitFor(() => a.refused.length === 1);
    server.nearestFreeHidingSpot = look;
    expect(a.refused[0]!.reason).toBe(trial.missing);
    expect(a.opened).toHaveLength(0);
    expect(sim(a).task).toBeNull();
    expect(wentOn).toBe(false);
    put(a, lighter);
    press(a);
    await waitFor(() => lighter.owner === a.id);
    put(a, letter);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ minigame: "letter", trial: true });
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: letter.id });
    await waitFor(() => a.closed.length === 1);
    expect(sim(a).tasks[0].done).toBe(true);
    // The lighter is kept.
    expect(lighter.owner).toBe(a.id);
    await leave();
  }, 20000);

  it("keeps what you have done when you step away, all tries counting together", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true });
    const a = seats[0]!;
    server.items[0].owner = a.id;
    const open = async (n: number) => {
      put(a, letter);
      press(a);
      await waitFor(() => a.opened.length === n);
    };
    const stop = async (n: number, message: string, body?: unknown) => {
      a.room.send(message, body);
      await waitFor(() => a.closed.length === n);
    };
    await open(1);
    sim(a).task.elapsed = config.tasks.serverMinSec - 2;
    await stop(1, "taskCancel");
    // Time away does not count.
    await pause(700);
    await open(2);
    expect(sim(a).task.elapsed).toBeGreaterThanOrEqual(config.tasks.serverMinSec - 2);
    expect(sim(a).task.elapsed).toBeLessThan(config.tasks.serverMinSec - 1.5);
    await stop(2, "taskDone", { stationId: letter.id });
    expect(a.closed[1]!.reason).toBe("cancelled");
    await open(3);
    sim(a).task.elapsed += 2;
    await stop(3, "taskDone", { stationId: letter.id });
    expect(a.closed[2]!.reason).toBe("done");
    expect(sim(a).tasks[0].done).toBe(true);
    await leave();
  }, 20000);

  it("an old task starts over when you step away, as before", async () => {
    const { seats, sim, put, press, leave } = await night(1);
    const a = seats[0]!;
    put(a, letter);
    press(a);
    await waitFor(() => a.opened.length === 1);
    sim(a).task.elapsed = 6;
    a.room.send("taskCancel");
    await waitFor(() => a.closed.length === 1);
    press(a);
    await waitFor(() => a.opened.length === 2);
    expect(sim(a).task.elapsed).toBeLessThan(1);
    await leave();
  }, 20000);

  it("friends nearby see the flame and the paper, and nobody farther does", async () => {
    const { seats, server, sim, put, press, leave } = await night(3, { trialTasks: true });
    const [a, b, c] = seats as [Seat, Seat, Seat];
    const looks: Record<string, any> = {};
    for (const s of [b, c]) s.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks[s.id] = m.list));
    server.items[0].owner = a.id;
    put(a, letter);
    put(b, { x: letter.x + 2, z: letter.z });
    put(c, map.tasks.find((t) => t.id === "task-stove")!);
    // Nothing from someone who is not working on it.
    b.room.send("taskLook", { lit: true, open: true, strikes: 1, heat: 1, burned: 0, sway: 0 });
    await pause(100);
    expect(server.taskLooks.size).toBe(0);
    press(a);
    await waitFor(() => a.opened.length === 1);
    a.room.send("taskLook", { lit: true, open: true, strikes: 2.7, heat: 0.5, burned: -3, sway: 99 });
    const want = { stationId: letter.id, by: a.id, lit: true, open: true, strikes: 2, heat: 0.5, burned: 0, sway: config.tasks.hands.lighter.swayM };
    await waitFor(() => looks[b.id]?.length === 1);
    expect(looks[b.id][0]).toEqual(want);
    expect(looks[c.id]).toEqual([]);
    // Nonsense in the new parts counts as nothing, and no count is past the most.
    a.room.send("taskLook", { lit: 1, open: "yes", strikes: NaN, heat: 0.5, burned: 0, sway: 0 });
    await waitFor(() => looks[b.id]?.[0]?.strikes === 0);
    expect(looks[b.id][0]).toMatchObject({ lit: false, open: false });
    a.room.send("taskLook", { lit: true, open: true, strikes: 1e9, heat: 0.5, burned: 0, sway: 0 });
    await waitFor(() => looks[b.id]?.[0]?.strikes === config.tasks.hands.lighter.strikesMax);
    a.room.send("taskLook", "nonsense");
    a.room.send("taskCancel");
    await waitFor(() => looks[b.id]?.[0]?.by === "");
    // Half done it stays, without the flame.
    expect(looks[b.id][0]).toMatchObject({ lit: false, open: false, heat: 0.5, sway: 0 });
    press(a);
    await waitFor(() => a.opened.length === 2);
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: letter.id });
    await waitFor(() => looks[b.id]?.length === 0);
    await leave();
  }, 20000);

  it("the possessed's fake burning looks to a friend exactly as a real one", async () => {
    const seen = async (possessed: boolean) => {
      const { seats, server, sim, put, press, leave } = await night(4, { trialTasks: true, possessed });
      const a = seats[0]!;
      const b = seats[1]!;
      // The dealt role is random otherwise: this one is whichever is wanted.
      sim(a).role = possessed ? "possessed" : "investigator";
      let looks: any[] = [];
      b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
      server.items[0].owner = a.id;
      put(a, letter);
      put(b, { x: letter.x + 2, z: letter.z });
      const shots: any[] = [];
      const note = () => shots.push(looks.map((l) => ({ ...l, by: l.by === a.id ? "them" : l.by })));
      press(a);
      await waitFor(() => a.opened.length === 1);
      a.room.send("taskLook", { lit: true, open: true, strikes: 3, heat: 1, burned: 0.4, sway: 0.01 });
      await waitFor(() => looks.length === 1);
      note();
      a.room.send("taskCancel");
      await waitFor(() => looks[0]?.by === "");
      note();
      press(a);
      await waitFor(() => a.opened.length === 2);
      sim(a).task.elapsed = config.tasks.serverMinSec + 1;
      a.room.send("taskDone", { stationId: letter.id });
      await waitFor(() => looks.length === 0);
      await waitFor(() => sim(a).tasks[0].done);
      shots.push(server.state.stations.get(letter.id).done);
      expect(a.closed.at(-1)!.reason).toBe("done");
      await leave();
      return shots;
    };
    expect(await seen(true)).toEqual(await seen(false));
  }, 30000);

  it("a dropped lighter goes back after a while, but never before someone's eyes", async () => {
    const { seats, server, put, leave } = await night(2, { trialTasks: true });
    const b = seats[1]!;
    const lighter = server.items[0];
    const home = { x: lighter.homeX, z: lighter.homeZ, heightM: lighter.homeHeightM };
    server.returnLost(config.bag.returnSec + 1);
    expect(lighter).toMatchObject({ owner: "", lostSec: 0, ...home });
    lighter.owner = b.id;
    put(b, map.spawns[0]!);
    b.room.send("dropItem", { id: lighter.id });
    await waitFor(() => lighter.owner === "");
    server.returnLost(config.bag.returnSec + 1);
    expect(lighter.heightM).toBe(0);
    for (const s of seats) put(s, map.tasks.find((t) => t.id === "task-stove")!);
    await pause(60);
    server.returnLost(0.1);
    expect(lighter).toMatchObject({ owner: "", ...home });
    await leave();
  }, 20000);

  it("cannot be finished without the lighter, whatever the game says", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true });
    const a = seats[0]!;
    server.items[0].owner = a.id;
    put(a, letter);
    press(a);
    await waitFor(() => a.opened.length === 1);
    server.items[0].owner = "";
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: letter.id });
    await waitFor(() => a.closed.length === 1);
    expect(sim(a).tasks[0].done).toBe(false);
    await leave();
  }, 20000);

  it("lays one lighter for each holder, the possessed too, in different places", async () => {
    const { seats, server, sim, leave } = await night(3, { trialTasks: true, possessed: true });
    expect(seats.some((s) => sim(s).role === "possessed")).toBe(true);
    expect(server.items).toHaveLength(3);
    expect(new Set(server.items.map((i: any) => `${i.x},${i.z}`)).size).toBe(3);
    await leave();
  }, 20000);

  it("a Wisp needs no lighter", async () => {
    const { seats, server, player, put, press, leave } = await night(3, { trialTasks: true });
    const a = seats[0]!;
    server.becomeWisp(player(a));
    put(a, letter);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.refused).toHaveLength(0);
    await leave();
  }, 20000);

  it("a task given later brings its lighter, once", async () => {
    const { seats, server, leave } = await night(1, { trialTasks: true, giveLate: true });
    expect(server.items).toHaveLength(0);
    for (let i = 0; i < 2; i++) {
      seats[0]!.room.send("debug", { giveTask: letter.id });
      await pause(120);
      expect(server.items).toHaveLength(1);
    }
    await leave();
  }, 20000);

  it("a rematch lays them afresh", async () => {
    const { seats, server, start, leave } = await night(2, { trialTasks: true });
    const old = server.items.map((i: any) => i.id);
    server.state.winner = "possessed";
    seats[0]!.room.send("rematch");
    await waitFor(() => server.state.stage === "waiting");
    expect(server.items).toHaveLength(0);
    await start();
    expect(server.items).toHaveLength(2);
    expect(server.items.some((i: any) => old.includes(i.id))).toBe(false);
    await leave();
  }, 20000);

  it("a dropped lighter lies on the floor, and goes back up where it lay when its owner leaves", async () => {
    const { seats, server, put, leave } = await night(3, { trialTasks: true });
    const b = seats[1]!;
    const lighter = server.items[0];
    const home = { x: lighter.x, z: lighter.z, heightM: lighter.heightM };
    expect(home.heightM).toBeGreaterThan(0);
    lighter.owner = b.id;
    put(b, map.spawns[0]!);
    b.room.send("dropItem", { id: lighter.id });
    await waitFor(() => lighter.owner === "");
    expect(lighter.heightM).toBe(0);
    lighter.owner = b.id;
    await b.room.leave();
    await waitFor(() => !server.state.players.has(b.id));
    expect(lighter).toMatchObject({ owner: "", ...home });
    await leave();
  }, 20000);

  it("a task that needs nothing fetched lays nothing out, opens at once and is kept when you step away", async () => {
    const { seats, server, sim, put, press, leave } = await night(2, { trialTasks: true, task: mirror.id });
    const a = seats[0]!;
    expect(server.items).toHaveLength(0);
    put(a, mirror);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ minigame: "mirror", trial: true });
    sim(a).task.elapsed = 5;
    a.room.send("taskCancel");
    await waitFor(() => a.closed.length === 1);
    press(a);
    await waitFor(() => a.opened.length === 2);
    expect(sim(a).task.elapsed).toBeGreaterThanOrEqual(5);
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: mirror.id });
    await waitFor(() => sim(a).tasks[0].done);
    await leave();
  }, 20000);

  it("the mirror opens as it always did in a real night", async () => {
    const { seats, put, press, leave } = await night(1, { task: mirror.id });
    const a = seats[0]!;
    put(a, mirror);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toEqual({ stationId: mirror.id, minigame: "mirror", title: mirror.name });
    await leave();
  }, 20000);

  it("friends nearby see the palm and the fog, whatever is sent is made sense of, and half wiped it stays", async () => {
    const { seats, sim, put, press, leave } = await night(2, { trialTasks: true, task: mirror.id });
    const [a, b] = seats as [Seat, Seat];
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    put(a, mirror);
    put(b, { x: mirror.x, z: mirror.z - 2 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    a.room.send("taskLook", { wiping: true, u: 0.5, v: -9, starts: 1.9, fog: fogged("a0"), lit: true });
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: mirror.id, by: a.id, wiping: true, u: 0.5, v: -1, starts: 1, fog: fogged("a0") });
    // Nonsense: a fog that is no fog leaves the last one, the rest counts as nothing.
    for (const fog of ["zz", fogged("zz"), fogged("a0") + "00", 7, null]) {
      a.room.send("taskLook", { wiping: 1, u: NaN, v: "x", starts: 1e9, fog });
      await pause(60);
    }
    await waitFor(() => looks[0]?.starts === config.tasks.hands.wipe.startsMax);
    expect(looks[0]).toMatchObject({ wiping: false, u: 0, v: 0, fog: fogged("a0") });
    a.room.send("taskLook", { wiping: true, u: 0, v: 0, starts: 2, fog: fogged("30") });
    await waitFor(() => looks[0]?.fog === fogged("30"));
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toEqual({ stationId: mirror.id, by: "", wiping: false, u: 0, v: 0, starts: 2, fog: fogged("30") });
    press(a);
    await waitFor(() => a.opened.length === 2);
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: mirror.id });
    await waitFor(() => looks.length === 0);
    await leave();
  }, 20000);

  it("a first look with no fog in it shows the glass all fogged", async () => {
    const { seats, server, put, press, leave } = await night(1, { trialTasks: true, task: mirror.id });
    const a = seats[0]!;
    put(a, mirror);
    press(a);
    await waitFor(() => a.opened.length === 1);
    a.room.send("taskLook", { wiping: true, u: 0, v: 0, starts: 0 });
    await waitFor(() => server.taskLooks.size === 1);
    expect(server.taskLooks.get(mirror.id).fog).toBe(fogged("ff"));
    await leave();
  }, 20000);

  it("the possessed's fake wiping looks to a friend exactly as a real one", async () => {
    const seen = async (possessed: boolean) => {
      const { seats, server, sim, put, press, leave } = await night(4, { trialTasks: true, possessed, task: mirror.id });
      const [a, b] = seats as [Seat, Seat];
      sim(a).role = possessed ? "possessed" : "investigator";
      let looks: any[] = [];
      b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
      put(a, mirror);
      put(b, { x: mirror.x, z: mirror.z - 2 });
      const shots: any[] = [];
      const note = () => shots.push(looks.map((l) => ({ ...l, by: l.by === a.id ? "them" : l.by })));
      press(a);
      await waitFor(() => a.opened.length === 1);
      a.room.send("taskLook", { wiping: true, u: 0.3, v: 0.2, starts: 1, fog: fogged("40") });
      await waitFor(() => looks.length === 1);
      note();
      a.room.send("taskCancel");
      await waitFor(() => looks[0]?.by === "");
      note();
      press(a);
      await waitFor(() => a.opened.length === 2);
      sim(a).task.elapsed = config.tasks.serverMinSec + 1;
      a.room.send("taskDone", { stationId: mirror.id });
      await waitFor(() => looks.length === 0);
      await waitFor(() => sim(a).tasks[0].done);
      shots.push(server.state.stations.get(mirror.id).done);
      await leave();
      return shots;
    };
    expect(await seen(true)).toEqual(await seen(false));
  }, 30000);

  it("friends nearby see the hand on the piano and its counts; what is nonsense counts as nothing; stepping away keeps the rounds", async () => {
    const { seats, sim, put, press, leave } = await night(2, { trialTasks: true, task: piano.id });
    const [a, b] = seats as [Seat, Seat];
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    put(a, piano);
    put(b, { x: piano.x + 2, z: piano.z });
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: piano.id, minigame: "piano" });
    const good = { key: 2.5, presses: 4, wrongs: 1, notes: 9, note: 7, round: 1 };
    a.room.send("taskLook", { ...good, lit: true, fog: "ff" });
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: piano.id, by: a.id, ...good });
    a.room.send("taskLook", { key: 1e9, presses: -4, wrongs: NaN, notes: "x", note: 99, round: 1e9 });
    await waitFor(() => looks[0]?.key === config.tasks.hands.piano.keys - 1);
    expect(looks[0]).toEqual({ stationId: piano.id, by: a.id, key: 7, presses: 0, wrongs: 0, notes: 0, note: 7, round: config.tasks.hands.piano.rounds });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.round === 1);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toEqual({ stationId: piano.id, by: "", ...good });
    press(a);
    await waitFor(() => a.opened.length === 2);
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: piano.id });
    await waitFor(() => looks.length === 0);
    await leave();
  }, 20000);

  it("the piano opens as it always did in a real night, and shows friends nothing", async () => {
    const { seats, server, put, press, leave } = await night(1, { task: piano.id });
    const a = seats[0]!;
    put(a, piano);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toEqual({ stationId: piano.id, minigame: "piano", title: piano.name });
    a.room.send("taskLook", { key: 1, presses: 1, wrongs: 0, notes: 0, note: 0, round: 0 });
    await pause(100);
    expect(server.taskLooks.size).toBe(0);
    await leave();
  }, 20000);

  it("the possessed's fake playing looks to a friend exactly as a real one", async () => {
    const seen = async (possessed: boolean) => {
      const { seats, sim, put, press, leave } = await night(4, { trialTasks: true, possessed, task: piano.id });
      const [a, b] = seats as [Seat, Seat];
      sim(a).role = possessed ? "possessed" : "investigator";
      let looks: any[] = [];
      b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
      put(a, piano);
      put(b, { x: piano.x + 2, z: piano.z });
      const shots: any[] = [];
      const note = () => shots.push(looks.map((l) => ({ ...l, by: l.by === a.id ? "them" : l.by })));
      press(a);
      await waitFor(() => a.opened.length === 1);
      a.room.send("taskLook", { key: 3, presses: 5, wrongs: 1, notes: 8, note: 2, round: 1 });
      await waitFor(() => looks.length === 1);
      note();
      a.room.send("taskCancel");
      await waitFor(() => looks[0]?.by === "");
      note();
      press(a);
      await waitFor(() => a.opened.length === 2);
      sim(a).task.elapsed = config.tasks.serverMinSec + 1;
      a.room.send("taskDone", { stationId: piano.id });
      await waitFor(() => looks.length === 0);
      await leave();
      return shots;
    };
    expect(await seen(true)).toEqual(await seen(false));
  }, 30000);

  it("the clock needs its winding key: without it E says so; with it the task opens, and the key is kept", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true, task: clock.id });
    const a = seats[0]!;
    expect(server.items).toHaveLength(1);
    const key = server.items[0];
    expect(key.kind).toBe("windingKey");
    expect(clock.trial!.errand!.places).toContainEqual({ x: key.x, z: key.z, heightM: key.heightM });
    put(a, clock);
    press(a);
    await waitFor(() => a.refused.length === 1);
    expect(a.refused[0]!.reason).toBe(clock.trial!.errand!.missing);
    expect(sim(a).task).toBeNull();
    put(a, key);
    press(a);
    await waitFor(() => key.owner === a.id);
    put(a, clock);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: clock.id, minigame: "clock", trial: true });
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: clock.id });
    await waitFor(() => a.closed.length === 1);
    expect(sim(a).tasks[0].done).toBe(true);
    expect(key.owner).toBe(a.id);
    await leave();
  }, 20000);

  it("friends nearby see the door, the key, the winding and the hands; what is nonsense counts as nothing; stepping away leaves the door and the time", async () => {
    const { seats, server, sim, put, press, leave } = await night(2, { trialTasks: true, task: clock.id });
    const [a, b] = seats as [Seat, Seat];
    for (const s of seats) server.items.find((i: any) => !i.owner).owner = s.id;
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    put(a, clock);
    put(b, { x: clock.x + 1.5, z: clock.z - 1.5 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    const good = { door: 1, fitted: true, grip: true, turn: 45, wound: 0.5, setting: false, minutes: 395 };
    a.room.send("taskLook", { ...good, key: 3, lit: true });
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: clock.id, by: a.id, ...good });
    a.room.send("taskLook", { door: 9, fitted: "yes", grip: 1, turn: -90, wound: 7, setting: 1, minutes: 1500 });
    await waitFor(() => looks[0]?.door === 1 && looks[0]?.fitted === false);
    expect(looks[0]).toEqual({ stationId: clock.id, by: a.id, door: 1, fitted: false, grip: false, turn: 270, wound: 1, setting: false, minutes: 60 });
    a.room.send("taskLook", { door: NaN, fitted: true, grip: true, turn: "x", wound: -1, setting: true, minutes: Infinity });
    await waitFor(() => looks[0]?.fitted === true);
    expect(looks[0]).toEqual({ stationId: clock.id, by: a.id, door: 0, fitted: true, grip: true, turn: 0, wound: 0, setting: true, minutes: 0 });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.minutes === 395);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toEqual({ stationId: clock.id, by: "", ...good, fitted: false, grip: false, setting: false });
    press(a);
    await waitFor(() => a.opened.length === 2);
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: clock.id });
    await waitFor(() => looks.length === 0);
    await leave();
  }, 20000);

  it("the clock opens as it always did in a real night, needs no key and shows friends nothing", async () => {
    const { seats, server, put, press, leave } = await night(1, { task: clock.id });
    const a = seats[0]!;
    expect(server.items).toHaveLength(0);
    put(a, clock);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toEqual({ stationId: clock.id, minigame: "clock", title: clock.name });
    a.room.send("taskLook", { door: 1, fitted: true, grip: true, turn: 10, wound: 0.2, setting: false, minutes: 10 });
    await pause(100);
    expect(server.taskLooks.size).toBe(0);
    await leave();
  }, 20000);

  it("the possessed's fake winding looks to a friend exactly as a real one", async () => {
    const seen = async (possessed: boolean) => {
      const { seats, server, sim, put, press, leave } = await night(4, { trialTasks: true, possessed, task: clock.id });
      const [a, b] = seats as [Seat, Seat];
      sim(a).role = possessed ? "possessed" : "investigator";
      server.items.find((i: any) => !i.owner).owner = a.id;
      let looks: any[] = [];
      b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
      put(a, clock);
      put(b, { x: clock.x + 1.5, z: clock.z - 1.5 });
      const shots: any[] = [];
      const note = () => shots.push(looks.map((l) => ({ ...l, by: l.by === a.id ? "them" : l.by })));
      press(a);
      await waitFor(() => a.opened.length === 1);
      a.room.send("taskLook", { door: 0.6, fitted: true, grip: false, turn: 80, wound: 0.3, setting: false, minutes: 200 });
      await waitFor(() => looks.length === 1);
      note();
      a.room.send("taskCancel");
      await waitFor(() => looks[0]?.by === "");
      note();
      press(a);
      await waitFor(() => a.opened.length === 2);
      sim(a).task.elapsed = config.tasks.serverMinSec + 1;
      a.room.send("taskDone", { stationId: clock.id });
      await waitFor(() => looks.length === 0);
      await leave();
      return shots;
    };
    expect(await seen(true)).toEqual(await seen(false));
  }, 30000);

  it("the switchboard needs the operator's notes: without them E says so; with them the task opens, and the notes are kept", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true, task: switchboard.id });
    const a = seats[0]!;
    expect(server.items).toHaveLength(1);
    const notes = server.items[0];
    expect(notes.kind).toBe("operatorNotes");
    expect(switchboard.trial!.errand!.places).toContainEqual({ x: notes.x, z: notes.z, heightM: notes.heightM });
    put(a, switchboard);
    press(a);
    await waitFor(() => a.refused.length === 1);
    expect(a.refused[0]!.reason).toBe(switchboard.trial!.errand!.missing);
    expect(sim(a).task).toBeNull();
    put(a, notes);
    press(a);
    await waitFor(() => notes.owner === a.id);
    put(a, switchboard);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: switchboard.id, minigame: "switchboard", trial: true });
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: switchboard.id });
    await waitFor(() => a.closed.length === 1);
    expect(sim(a).tasks[0].done).toBe(true);
    expect(notes.owner).toBe(a.id);
    await leave();
  }, 20000);

  it("friends nearby see the notes, the plug in hand, the cables home, the sparks and the calls; nonsense counts as nothing; stepping away leaves what is home", async () => {
    const { seats, server, put, press, sim, leave } = await night(2, { trialTasks: true, task: switchboard.id });
    const [a, b] = seats as [Seat, Seat];
    for (const s of seats) server.items.find((i: any) => !i.owner).owner = s.id;
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    put(a, switchboard);
    put(b, { x: switchboard.x + 1.5, z: switchboard.z - 1.5 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    const good = { plugs: 5, held: 1, u: 0.1, v: 0.05, lift: 1, jack: 6, push: 0.4, sparks: 2, spark: 3, notes: 2, pulling: -1, pull: 0, calls: false };
    a.room.send("taskLook", { ...good, minutes: 30, fog: "ff" });
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: switchboard.id, by: a.id, ...good });
    const { cables, jacks, halfU, topV } = config.tasks.hands.plugBoard;
    a.room.send("taskLook", { plugs: 999, held: 9, u: 5, v: 5, lift: 3, jack: 99, push: -2, sparks: -4, spark: 40, notes: 9, pulling: 7, pull: 2, calls: "yes" });
    await waitFor(() => looks[0]?.plugs !== 5);
    expect(looks[0]).toEqual({ stationId: switchboard.id, by: a.id, plugs: 2 ** cables - 1, held: cables - 1, u: halfU, v: topV, lift: 1, jack: jacks - 1, push: 0, sparks: 0, spark: jacks - 1, notes: 4, pulling: cables - 1, pull: 1, calls: false });
    a.room.send("taskLook", { plugs: NaN, held: "x", u: -Infinity, v: null, lift: {}, jack: -7, push: 0.5, sparks: 1.7, spark: -3, notes: -1, pulling: -9, pull: "1", calls: true });
    await waitFor(() => looks[0]?.calls === true);
    expect(looks[0]).toEqual({ stationId: switchboard.id, by: a.id, plugs: 0, held: 0, u: 0, v: 0, lift: 0, jack: -1, push: 0.5, sparks: 1, spark: -1, notes: 0, pulling: -1, pull: 0, calls: true });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.plugs === 5);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toEqual({ stationId: switchboard.id, by: "", ...good, held: -1, lift: 0, jack: -1, push: 0, notes: 0, pulling: -1, pull: 0, calls: false });
    // Stepping away while the cords are being pulled out at the end: every cable stays home.
    press(a);
    await waitFor(() => a.opened.length === 2);
    a.room.send("taskLook", { ...good, held: -1, jack: -1, plugs: 2 ** cables - 2, pulling: 1, pull: 0.5 });
    await waitFor(() => looks[0]?.by === a.id);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0].plugs).toBe(2 ** cables - 1);
    press(a);
    await waitFor(() => a.opened.length === 3);
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: switchboard.id });
    await waitFor(() => looks.length === 0);
    await leave();
  }, 20000);

  it("a big thing hangs from the hand: it cannot be put away, nothing else big is taken with it, the bucket does not slow you and coal does", async () => {
    const { seats, server, sim, player, put, press, leave } = await night(1, { trialTasks: true, task: roses.id });
    const a = seats[0]!;
    expect(server.items).toHaveLength(1);
    const bucket = server.items[0];
    expect(bucket.kind).toBe("bucket");
    put(a, bucket);
    press(a);
    await waitFor(() => bucket.owner === a.id);
    // Straight into the hand, and it stays there.
    await waitFor(() => player(a).holding === "bucket");
    expect(sim(a).held).toBe(bucket.id);
    a.room.send("hold", { what: "" });
    await waitFor(() => a.refused.length === 1);
    expect(a.refused[0]!.reason).toBe("Too big for the bag: put it down first.");
    expect(player(a).holding).toBe("bucket");
    expect(server.moveMode(player(a))).toBe("normal");
    // A scuttle by them: their hands are full.
    server.spawnItem("coalScuttle", bucket.x, bucket.z);
    const coal = server.items.find((i: any) => i.kind === "coalScuttle");
    press(a);
    await waitFor(() => a.refused.length === 2);
    expect(a.refused[1]!.reason).toBe("Your hands are full.");
    expect(coal.owner).toBe("");
    // Put down, the hand is free for the coal, which slows them.
    a.room.send("dropItem", { id: bucket.id });
    await waitFor(() => bucket.owner === "" && player(a).holding === "");
    bucket.x += 3;
    press(a);
    await waitFor(() => coal.owner === a.id && player(a).holding === "coalScuttle");
    expect(server.moveMode(player(a))).toBe("carry");
    // Downed, it falls with everything else.
    server.dropAllItems(a.id, { x: 0, z: 0 });
    expect(coal.owner).toBe("");
    await leave();
  }, 20000);

  it("the furnace needs one scuttle or two, rolled for each player once; the night lays out as many as they need", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true, task: boiler.id });
    const a = seats[0]!;
    const errand = boiler.trial!.errand!;
    expect(errand.countMin).toBe(1);
    expect(errand.count).toBe(2);
    // Rolled as the night starts, and kept.
    const need = sim(a).tasks[0].need;
    expect([1, 2]).toContain(need);
    expect(server.items).toHaveLength(need);
    server.spawnErrandItems();
    expect(sim(a).tasks[0].need).toBe(need);
    // Over many players' tasks, both come up.
    const seen = new Set<number>();
    for (let i = 0; i < 60; i++) seen.add(server.needOf(boiler, {}));
    expect([...seen].sort()).toEqual([1, 2]);
    // Pinned for trying each case (debug servers only), the next task given needs that many.
    a.room.send("debug", { errandNeed: 1, giveTask: boiler.id });
    await waitFor(() => sim(a).tasks[0].need === 1);
    const coal = server.items.find((i: any) => !i.owner);
    put(a, coal);
    press(a);
    await waitFor(() => coal.owner === a.id);
    put(a, boiler);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: boiler.id, trial: true, brought: 1, need: 1 });
    // One needed and burnt: it is done.
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: boiler.id });
    await waitFor(() => a.closed.length === 1);
    expect(a.closed[0]!.reason).toBe("done");
    expect(sim(a).tasks[0].done).toBe(true);
    await leave();
  }, 20000);

  it("the furnace needing two scuttles has them brought one at a time and set down as it opens; with one there it opens again; a Wisp brings both", async () => {
    const { seats, server, sim, player, put, press, leave } = await night(2, { trialTasks: true, task: boiler.id, need: 2 });
    const [a, b] = [seats[0]!, seats[1]!];
    // Two for each who has the task, in different places.
    expect(server.items).toHaveLength(4);
    expect(server.items.every((i: any) => i.kind === "coalScuttle")).toBe(true);
    expect(new Set(server.items.map((i: any) => `${i.x},${i.z}`)).size).toBe(4);
    for (const i of server.items) expect(boiler.trial!.errand!.places).toContainEqual({ x: i.x, z: i.z, heightM: i.heightM });
    put(a, boiler);
    press(a);
    await waitFor(() => a.refused.length === 1);
    expect(a.refused[0]!.reason).toBe(boiler.trial!.errand!.missing);
    const take = async (n: number) => {
      const coal = server.items.find((i: any) => !i.owner);
      put(a, coal);
      press(a);
      await waitFor(() => coal.owner === a.id);
      put(a, boiler);
      press(a);
      await waitFor(() => a.opened.length === n);
      return coal;
    };
    const first = await take(1);
    expect(a.opened[0]).toMatchObject({ stationId: boiler.id, trial: true, brought: 1, need: 2 });
    // With one of two there, finishing is refused (and what is there stays).
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: boiler.id });
    await waitFor(() => a.closed.length === 1);
    expect(a.closed[0]!.reason).toBe("cancelled");
    expect(sim(a).tasks[0].done).toBe(false);
    expect(sim(a).tasks[0].brought).toBe(1);
    press(a);
    await waitFor(() => a.opened.length === 2);
    // Set down at the furnace: gone from the hand and the house; the second still to fetch.
    expect(server.items).not.toContain(first);
    expect(player(a).holding).toBe("");
    expect(server.moveMode(player(a))).toBe("normal");
    a.room.send("taskCancel");
    await waitFor(() => a.closed.length === 2);
    // It opens again with what is there, and no more is laid out for it.
    press(a);
    await waitFor(() => a.opened.length === 3);
    expect(a.opened[2]!.brought).toBe(1);
    a.room.send("taskCancel");
    await waitFor(() => a.closed.length === 3);
    server.spawnErrandItems();
    expect(server.items).toHaveLength(3);
    await take(4);
    expect(a.opened[3]!.brought).toBe(2);
    expect(sim(a).tasks[0].brought).toBe(2);
    // With both burnt it is done, though neither is in the hand.
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: boiler.id });
    await waitFor(() => a.closed.length === 4);
    expect(a.closed[3]!.reason).toBe("done");
    expect(sim(a).tasks[0].done).toBe(true);
    // A Wisp brings them all.
    server.becomeWisp(player(b));
    put(b, boiler);
    press(b);
    await waitFor(() => b.opened.length === 1);
    expect(b.opened[0]!.brought).toBe(2);
    await leave();
  }, 30000);

  it("friends nearby see the furnace fed and the valve turned; nonsense is held to what it can show, no more scuttles than brought; stepping away keeps what is burnt", async () => {
    const { seats, server, put, press, leave } = await night(2, { trialTasks: true, task: boiler.id, need: 2 });
    const [a, b] = seats as [Seat, Seat];
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    const coal = server.items.find((i: any) => !i.owner && i.kind === "coalScuttle");
    put(a, coal);
    press(a);
    await waitFor(() => coal.owner === a.id);
    put(a, boiler);
    put(b, { x: boiler.x + 1.5, z: boiler.z - 1.5 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    const good = { hatch: 1, step: 2, brought: 1, fed: 0, set: 1, take: 1, tilt: 0.6, down: 0, coal: 0.4, flow: 0.1, fire: 0.5, fireTo: 0.6, choke: -1, blowback: 0.3, wheel: 0, handDeg: 0, regrip: -1, needle: 0.12, chokes: 1, blowbacks: 1, bangs: 0 };
    a.room.send("taskLook", { ...good, plugs: 3 });
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: boiler.id, by: a.id, ...good });
    const { coalPerSec, openDeg, regripDeg } = config.tasks.hands.furnace;
    a.room.send("taskLook", { hatch: 5, step: 99, brought: 2, fed: 9, set: 4, take: -1, tilt: 3, down: 2, coal: 7, flow: 9, fire: 2, fireTo: -3, choke: 5, blowback: -5, wheel: 1e6, handDeg: -1e6, regrip: 2, needle: 9, chokes: -1, blowbacks: 1e9, bangs: 2.5 });
    await waitFor(() => looks[0]?.step === 7);
    // Only one was brought: the look cannot show two.
    expect(looks[0]).toEqual({ stationId: boiler.id, by: a.id, hatch: 1, step: 7, brought: 1, fed: 1, set: 1, take: 0, tilt: 1, down: 1, coal: 1, flow: coalPerSec, fire: 1, fireTo: 0, choke: 1, blowback: -1, wheel: openDeg, handDeg: -regripDeg, regrip: 1, needle: 1, chokes: 0, blowbacks: config.tasks.hands.piano.countMax, bangs: 2 });
    a.room.send("taskLook", { hatch: NaN, step: "x", brought: null, fed: {}, set: "1", choke: "no" });
    await waitFor(() => looks[0]?.step === 0);
    expect(looks[0]).toMatchObject({ hatch: 0, brought: 0, fed: 0, set: 1, choke: -1, blowback: -1, regrip: -1 });
    // Stepping away mid-pour: the coal left stays in the scuttle, set down; the door stays open.
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.step === 2);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toEqual({ stationId: boiler.id, by: "", ...good, step: 1, take: 0, tilt: 0, flow: 0, blowback: -1 });
    // Stepping away with it emptied: it counts as burnt, and the furnace waits for the other.
    press(a);
    await waitFor(() => a.opened.length === 2);
    a.room.send("taskLook", { ...good, coal: 0, step: 3, down: 0.5 });
    await waitFor(() => looks[0]?.by === a.id);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toMatchObject({ fed: 1, coal: 1, step: 4, down: 0, hatch: 1 });
    await leave();
  }, 20000);

  it("friends nearby see the roses watered; nonsense is held to the bench; stepping away soaks in what stands and puts the bucket by", async () => {
    const { seats, server, put, press, leave } = await night(2, { trialTasks: true, task: roses.id });
    const [a, b] = seats as [Seat, Seat];
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    const bucket = server.items.find((i: any) => !i.owner && i.kind === "bucket");
    put(a, bucket);
    press(a);
    await waitFor(() => bucket.owner === a.id);
    put(a, roses);
    put(b, { x: roses.x + 1.5, z: roses.z - 1.5 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    const { soakNeed, poolMax, flowPerSec } = config.tasks.hands.waterRoses;
    const good = { pump: 0.5, step: 5, bag: 0, place: 1, lift: 1, water: 0.6, u: 0.1, tilt: 0.4, flow: 0.05, primed: 1, strokes: 4, coughs: 2, spills: 0, s0: soakNeed, p0: 0, s1: 0.1, p1: 0.02, s2: 0, p2: 0 };
    a.room.send("taskLook", good);
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: roses.id, by: a.id, ...good });
    a.room.send("taskLook", { ...good, pump: 9, u: 9, flow: 9, primed: 0.2, s1: 9, p1: 9 });
    await waitFor(() => looks[0]?.pump === 1);
    expect(looks[0]).toMatchObject({ u: 0.75, flow: flowPerSec, primed: 0, s1: soakNeed, p1: poolMax });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.pump === 0.5);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toMatchObject({ pump: 0, tilt: 0, flow: 0, step: 0, p1: 0, s0: soakNeed });
    // The pool left at the second pot soaks in.
    expect((looks[0] as any).s1).toBeCloseTo(0.12, 9);
    await leave();
  }, 20000);

  it("the tasks only given to try them are dealt in no night, real or for trying", async () => {
    const only = map.tasks.filter((t) => t.trial?.only).map((t) => t.id);
    expect(only).toEqual(expect.arrayContaining([fuses.id, safe.id, guest.id]));
    for (const trialTasks of [false, true]) {
      const { server, leave } = await night(1, { trialTasks });
      for (let i = 0; i < 300; i++) for (const t of server.dealTasks()) expect(only).not.toContain(t.stationId);
      await leave();
    }
  }, 20000);

  it("the power panel needs a fuse: without it E says so; with it the fuse goes into the panel, and it opens again without one", async () => {
    const { seats, server, sim, put, press, leave } = await night(1, { trialTasks: true, task: fuses.id });
    const a = seats[0]!;
    expect(server.items).toHaveLength(1);
    const fuse = server.items[0];
    expect(fuse.kind).toBe("fuse");
    expect(fuses.trial!.errand!.places).toContainEqual({ x: fuse.x, z: fuse.z, heightM: fuse.heightM });
    put(a, fuses);
    press(a);
    await waitFor(() => a.refused.length === 1);
    expect(a.refused[0]!.reason).toBe(fuses.trial!.errand!.missing);
    put(a, fuse);
    press(a);
    await waitFor(() => fuse.owner === a.id);
    put(a, fuses);
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: fuses.id, minigame: "fuses", trial: true, brought: 1, need: 1 });
    // It is in the panel's tray now, not in the bag.
    expect(server.items.some((i: any) => i.kind === "fuse")).toBe(false);
    a.room.send("taskCancel");
    await waitFor(() => sim(a).task === null);
    press(a);
    await waitFor(() => a.opened.length === 2);
    expect(a.opened[1]).toMatchObject({ brought: 1, need: 1 });
    sim(a).task.elapsed = config.tasks.serverMinSec + 1;
    a.room.send("taskDone", { stationId: fuses.id });
    await waitFor(() => a.closed.length === 2);
    expect(sim(a).tasks[0].done).toBe(true);
    await leave();
  }, 20000);

  it("friends nearby see the panel: the lever, the fuses drawn, the arcs and the lights; nonsense is held to the panel; stepping away bags a burnt fuse and lays the new one in the tray", async () => {
    const { seats, server, put, press, leave } = await night(2, { trialTasks: true, task: fuses.id });
    const [a, b] = seats as [Seat, Seat];
    for (const s of seats) server.items.find((i: any) => !i.owner).owner = s.id;
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    put(a, fuses);
    put(b, { x: fuses.x - 1.2, z: fuses.z + 1.5 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    const n = config.tasks.hands.fusePanel.fuses;
    const good = { mains: 0, step: 2, blown: 2, gone: 0, at: 2, stow: 1, insp: 0.5, bag: 0, back: 0, take: 0, tray: 1, push: 0, seated: 0, power: 0, arcs: 1, f0: 0, f1: 0, f2: 1, f3: 0 };
    a.room.send("taskLook", good);
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: fuses.id, by: a.id, ...good });
    a.room.send("taskLook", { ...good, mains: 7, step: 99, blown: 9, gone: 999, at: -5, insp: "x", tray: 0.7, arcs: -3, f1: 4, f3: NaN });
    await waitFor(() => looks[0]?.mains === 1);
    expect(looks[0]).toMatchObject({ mains: 1, step: 8, blown: n - 1, gone: 2 ** n - 1, at: -1, insp: 0, tray: 1, arcs: 0, f1: 1, f3: 0 });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.mains === 0);
    // Stepping away with the burnt fuse in hand: it goes to the bag, the slot is empty.
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toMatchObject({ step: 1, at: -1, insp: 0, gone: 1 << 2, f2: 1, f0: 0, tray: 1, mains: 0 });
    await leave();
  }, 20000);

  it("the safe needs nothing fetched; friends see the dial, the wheels, the handle and the door; nonsense is held to the safe; stepping away keeps the dial and the wheels", async () => {
    const { seats, server, put, press, leave } = await night(2, { trialTasks: true, task: safe.id });
    const [a, b] = seats as [Seat, Seat];
    expect(server.items).toHaveLength(0);
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    put(a, safe);
    put(b, { x: safe.x + 1.5, z: safe.z + 1.2 });
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: safe.id, minigame: "safe", trial: true });
    const good = { dial: 117, wheels: 1, handle: 0.4, door: 0, step: 0, give: 0.5, ticks: 12, contacts: 2, clunks: 1, spoils: 0, jams: 0 };
    a.room.send("taskLook", good);
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: safe.id, by: a.id, ...good });
    a.room.send("taskLook", { ...good, dial: -90, wheels: 9, handle: 3, door: -1, step: 5, ticks: "many", jams: Infinity });
    await waitFor(() => looks[0]?.dial === 270);
    expect(looks[0]).toMatchObject({ dial: 270, wheels: config.tasks.hands.safe.wheels, handle: 1, door: 0, step: 2, ticks: 0, jams: 0 });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.dial === 117);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toMatchObject({ dial: 117, wheels: 1, handle: 0, give: 0 });
    await leave();
  }, 20000);

  it("the guest needs nothing fetched and spends no shot; friends see the camera raised and each flash, never the guest; stepping away lowers it and keeps the photographs", async () => {
    const { seats, server, player, put, press, leave } = await night(2, { trialTasks: true, task: guest.id });
    const [a, b] = seats as [Seat, Seat];
    expect(server.items).toHaveLength(0);
    let looks: any[] = [];
    b.room.onMessage("taskLooks", (m: ServerMessages["taskLooks"]) => (looks = m.list));
    const shots = player(a).cameraShots;
    put(a, guest);
    put(b, { x: guest.x + 1.5, z: guest.z });
    press(a);
    await waitFor(() => a.opened.length === 1);
    expect(a.opened[0]).toMatchObject({ stationId: guest.id, minigame: "guest", trial: true });
    const good = { lens: 1, step: 1, shots: 2, flashes: 3, focus: 0.6, start: 1 };
    a.room.send("taskLook", { ...good, guestAt: 4 });
    await waitFor(() => looks.length === 1);
    expect(looks[0]).toEqual({ stationId: guest.id, by: a.id, ...good });
    a.room.send("taskLook", { ...good, lens: 2, step: -1, shots: 99, focus: "in" });
    await waitFor(() => looks[0]?.shots !== 2);
    expect(looks[0]).toMatchObject({ lens: 1, step: 0, shots: config.tasks.hands.guest.shots, focus: 0 });
    a.room.send("taskLook", good);
    await waitFor(() => looks[0]?.shots === 2);
    a.room.send("taskCancel");
    await waitFor(() => looks[0]?.by === "");
    expect(looks[0]).toMatchObject({ lens: 0, focus: 0, step: 0, shots: 2 });
    expect(player(a).cameraShots).toBe(shots);
    await leave();
  }, 20000);

  it("the safe's cards lie in different rooms, near enough to read, none on an errand's place; the guest stands inside Guest Room 3", async () => {
    const nav = await NavMap.create(map, [map.relicDoor!]);
    const cards = safe.trial!.cards!;
    expect(new Set(cards.map((c) => c.room)).size).toBe(cards.length);
    expect(cards.length).toBeGreaterThanOrEqual(config.tasks.hands.safe.wheels + 2);
    const taken = errands.flatMap((t) => t.trial!.errand!.places).map((p) => `${p.x},${p.z}`);
    for (const c of cards) {
      expect(taken).not.toContain(`${c.x},${c.z}`);
      const room = map.rooms.find((r) => c.x >= r.minX && c.x <= r.maxX && c.z >= r.minZ && c.z <= r.maxZ);
      expect(room?.name, JSON.stringify(c)).toBe(c.room);
      const at = nav.closest(c);
      expect(nav.leadsHome(at), JSON.stringify(c)).toBe(true);
      expect(Math.hypot(at.x - c.x, at.z - c.z), JSON.stringify(c)).toBeLessThan(config.bag.pickUpM - 0.3);
    }
    for (const p of guest.trial!.spots!) {
      const room = map.rooms.find((r) => p.x >= r.minX && p.x <= r.maxX && p.z >= r.minZ && p.z <= r.maxZ);
      expect(room?.name, JSON.stringify(p)).toBe("Guest Room 3");
      expect(Math.hypot(p.x - guest.x, p.z - guest.z), JSON.stringify(p)).toBeLessThan(config.tasks.hands.guest.nearM);
    }
  });

  it("every errand's places are reachable with the relic room locked, near enough to take from, and no two errands share one", async () => {
    const nav = await NavMap.create(map, [map.relicDoor!]);
    const all = errands.flatMap((t) => t.trial!.errand!.places);
    expect(new Set(all.map((p) => `${p.x},${p.z}`)).size).toBe(all.length);
    for (const p of all) {
      const at = nav.closest(p);
      expect(nav.leadsHome(at), JSON.stringify(p)).toBe(true);
      expect(Math.hypot(at.x - p.x, at.z - p.z), JSON.stringify(p)).toBeLessThan(config.bag.pickUpM - 0.3);
    }
  });

  it("no door or hiding place shares the spot where E is refused, so nobody is caught there", () => {
    for (const t of errands)
      for (const p of [...map.doors, ...map.hidingSpots])
        expect(Math.hypot(p.x - t.x, p.z - t.z), `${t.id} ${p.x},${p.z}`).toBeGreaterThan(config.tasks.useRangeM + config.interact.rangeM);
  });
});
