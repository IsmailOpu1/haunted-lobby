import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { Client, type Room } from "@colyseus/sdk";
import { matchMaker } from "colyseus";
import { config, ROOM_NAME, type ServerMessages } from "@haunted/shared";
import { marrowHotelGreybox } from "@haunted/maps";
import { createGameServer } from "./app.ts";

// The bag and fetched items (GDD 26.18).

const PORT = 2590;
const gameServer = createGameServer();
const endpoint = `ws://localhost:${PORT}`;
const pause = (ms: number) => new Promise((r) => setTimeout(r, ms));
const ITEM_ROOM = config.bag.slots - config.bag.reserved;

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
  bags: ServerMessages["bag"][];
  near: ServerMessages["itemsNear"][];
  refused: ServerMessages["bagRefused"][];
  hands: ServerMessages["handMove"][];
}

function seat(room: Room): Seat {
  const s: Seat = { room, id: room.sessionId, bags: [], near: [], refused: [], hands: [] };
  room.onMessage("*", () => {});
  room.onMessage("bag", (m: ServerMessages["bag"]) => s.bags.push(m));
  room.onMessage("itemsNear", (m: ServerMessages["itemsNear"]) => s.near.push(m));
  room.onMessage("handMove", (m: ServerMessages["handMove"]) => s.hands.push(m));
  room.onMessage("bagRefused", (m: ServerMessages["bagRefused"]) => s.refused.push(m));
  return s;
}

/** Players in the Main Hall on a quiet night: no ghost, no mystery. */
async function party(count: number) {
  const first = await new Client(endpoint).create(ROOM_NAME, { protocol: config.protocol, name: "P0" });
  const rooms = [first];
  for (let i = 1; i < count; i++) rooms.push(await new Client(endpoint).joinById(first.roomId, { protocol: config.protocol, name: `P${i}` }));
  const seats = rooms.map(seat);
  first.send("debug", { mystery: false });
  first.send("debug", { toggleGhost: true });
  first.send("debug", { startNow: true });
  await waitFor(() => first.state.stage === "night");
  const server = matchMaker.getLocalRoomById(first.roomId) as any;
  const spawn = marrowHotelGreybox.spawns[0]!;
  const put = (s: Seat, x: number, z: number) => server.placePlayer(server.sims.get(s.id), server.state.players.get(s.id), { x, z });
  seats.forEach((s) => put(s, spawn.x, spawn.z));
  const player = (s: Seat) => server.state.players.get(s.id);
  const press = (s: Seat) => {
    s.room.send("use", { down: true });
    s.room.send("use", { down: false });
  };
  /** Puts an item in a player's bag and waits until they are told. */
  const give = async (s: Seat) => {
    const before = server.items.length;
    server.spawnItem("lighter", player(s).x, player(s).z);
    const item = server.items[before];
    press(s);
    await waitFor(() => item.owner === s.id);
    await waitFor(() => s.bags.at(-1)?.items.some((i) => i.id === item.id) ?? false);
    return item as { id: string; owner: string; x: number; z: number };
  };
  // Leaving a room already left (or lost) never answers.
  const leave = () => Promise.all(rooms.filter((r) => r.connection.isOpen).map((r) => r.leave()));
  return { seats, server, spawn, put, player, press, give, leave };
}

describe("the bag (GDD 26.18)", () => {
  it("picks up, holds where a friend can see it, drops with G, and picks up again", async () => {
    const { seats, server, player, press, give, leave } = await party(2);
    const [a, b] = seats as [Seat, Seat];
    const item = await give(a);
    a.room.send("hold", { what: item.id });
    await waitFor(() => b.room.state.players.get(a.id).holding === "lighter");
    // The friend sees the thing, never the bag: no bag message of theirs ever had an item.
    expect(b.bags.every((m) => m.items.length === 0)).toBe(true);
    a.room.send("dropItem", { id: item.id });
    await waitFor(() => item.owner === "");
    await waitFor(() => b.room.state.players.get(a.id).holding === "");
    expect(a.bags.at(-1)).toEqual({ items: [], held: "" });
    await waitFor(() => b.near.at(-1)?.list.some((i) => i.id === item.id) ?? false);
    press(a);
    await waitFor(() => item.owner === a.id);
    await waitFor(() => b.near.at(-1)?.list.length === 0);
    expect(server.items).toHaveLength(1);
    expect(player(a).holding).toBe("");
    await leave();
  }, 20000);

  it("holds only what you have, and the hand empties when it is used up", async () => {
    const { seats, player, server, give, leave } = await party(2);
    const [a, b] = seats as [Seat, Seat];
    const item = await give(a);
    b.room.send("hold", { what: item.id });
    b.room.send("hold", { what: "relic" });
    b.room.send("hold", { what: "nonsense" });
    b.room.send("hold", {});
    await pause(200);
    expect(player(b).holding).toBe("");
    for (const what of ["salt", "camera"]) {
      b.room.send("hold", { what });
      await waitFor(() => player(b).holding === what);
    }
    player(b).cameraShots = 0;
    await waitFor(() => player(b).holding === "");
    expect(server.sims.get(b.id).held).toBe("");
    // Nobody can drop or give what is not theirs.
    b.room.send("dropItem", { id: item.id });
    b.room.send("giveItem", { id: item.id, to: b.id });
    b.room.send("giveItem", { id: item.id, to: a.id });
    await pause(200);
    expect(item.owner).toBe(a.id);
    await leave();
  }, 20000);

  it("tells players of items on the floor only when they are near", async () => {
    const { seats, server, spawn, put, leave } = await party(1);
    const a = seats[0]!;
    server.spawnItem("lighter", spawn.x, spawn.z);
    await waitFor(() => a.near.at(-1)?.list.length === 1);
    expect(Object.keys(a.near.at(-1)!.list[0]!).sort()).toEqual(["heightM", "id", "kind", "x", "z"]);
    put(a, spawn.x + config.bag.seeM + 1, spawn.z);
    await waitFor(() => a.near.at(-1)?.list.length === 0);
    await leave();
  }, 20000);

  it("picks up only what is in reach and in front, and leaves the rest of E alone", async () => {
    const { seats, server, spawn, player, press, leave } = await party(1);
    const a = seats[0]!;
    server.spawnItem("lighter", spawn.x, spawn.z + 1);
    const item = server.items[0];
    // Facing yaw 0 looks along -z: the item is behind.
    player(a).yaw = 0;
    press(a);
    await pause(150);
    expect(item.owner).toBe("");
    player(a).yaw = Math.PI;
    item.z = spawn.z + config.bag.pickUpM + 0.2;
    press(a);
    await pause(150);
    expect(item.owner).toBe("");
    item.z = spawn.z + 1;
    press(a);
    await waitFor(() => item.owner === a.id);
    await leave();
  }, 20000);

  it("does not reach through a wall", async () => {
    const { seats, server, spawn, player, press, leave } = await party(1);
    const a = seats[0]!;
    server.spawnItem("lighter", spawn.x, spawn.z - 1);
    const sight = server.physics.lineOfSight;
    server.physics.lineOfSight = () => false;
    player(a).yaw = 0;
    press(a);
    await pause(150);
    expect(server.items[0].owner).toBe("");
    server.physics.lineOfSight = sight;
    press(a);
    await waitFor(() => server.items[0].owner === a.id);
    await leave();
  }, 20000);

  it("holds 12 items beside salt, camera and relic, then E goes on to the next thing", async () => {
    const { seats, server, spawn, player, press, give, leave } = await party(2);
    const [a, b] = seats as [Seat, Seat];
    for (let i = 0; i < ITEM_ROOM; i++) await give(a);
    server.spawnItem("lighter", spawn.x, spawn.z);
    const extra = server.items.at(-1);
    // Full: the item stays, and the relic there can still be taken.
    const relic = server.relics[0];
    Object.assign(relic, { status: "dropped", x: spawn.x, z: spawn.z });
    press(a);
    await waitFor(() => player(a).relic === relic.id);
    press(a);
    await pause(150);
    expect(extra.owner).toBe("");
    // A full friend cannot be given more.
    press(b);
    await waitFor(() => extra.owner === b.id);
    b.room.send("giveItem", { id: extra.id, to: a.id });
    await waitFor(() => b.refused.length === 1);
    expect(b.refused[0]!.reason).toContain("full");
    expect(extra.owner).toBe(b.id);
    await leave();
  }, 30000);

  it("gives to a friend beside you, not across the room, hidden, downed or lost", async () => {
    const { seats, spawn, put, player, give, leave } = await party(2);
    const [a, b] = seats as [Seat, Seat];
    const item = await give(a);
    const tryGive = async () => {
      const before = a.refused.length;
      a.room.send("giveItem", { id: item.id, to: b.id });
      await waitFor(() => a.refused.length > before);
      expect(item.owner).toBe(a.id);
    };
    put(b, spawn.x + config.bag.giveM + 1, spawn.z);
    await tryGive();
    put(b, spawn.x, spawn.z);
    player(b).hidingSpot = marrowHotelGreybox.hidingSpots[0]!.id;
    await tryGive();
    player(b).hidingSpot = "";
    player(b).connected = false;
    await tryGive();
    player(b).connected = true;
    a.room.send("hold", { what: item.id });
    await waitFor(() => player(a).holding === "lighter");
    a.room.send("giveItem", { id: item.id, to: b.id });
    await waitFor(() => item.owner === b.id);
    await waitFor(() => player(a).holding === "");
    await waitFor(() => b.bags.at(-1)?.items.length === 1);
    expect(a.bags.at(-1)!.items).toEqual([]);
    await leave();
  }, 20000);

  it("drops everything where you are downed", async () => {
    const { seats, server, spawn, player, press, give, leave } = await party(2);
    const a = seats[0]!;
    const one = await give(a);
    const two = await give(a);
    a.room.send("hold", { what: one.id });
    await waitFor(() => player(a).holding === "lighter");
    server.downPlayer(a.id);
    for (const item of [one, two]) expect(item).toMatchObject({ owner: "", x: spawn.x, z: spawn.z });
    await waitFor(() => a.bags.at(-1)?.items.length === 0 && a.bags.at(-1)?.held === "");
    expect(player(a).holding).toBe("");
    // Downed, you take nothing, hold nothing.
    press(a);
    a.room.send("hold", { what: "salt" });
    await pause(150);
    expect(one.owner).toBe("");
    expect(player(a).holding).toBe("");
    await leave();
  }, 20000);

  it("pulled from a hiding spot, the items fall outside it", async () => {
    const { seats, server, put, player, give, leave } = await party(2);
    const a = seats[0]!;
    const item = await give(a);
    const spot = marrowHotelGreybox.hidingSpots[0]!;
    put(a, spot.exit.x, spot.exit.z);
    player(a).hidingSpot = spot.id;
    a.room.send("dropItem", { id: item.id });
    await pause(150);
    expect(item.owner).toBe(a.id);
    server.downPlayer(a.id);
    expect(item).toMatchObject({ owner: "", x: spot.exit.x, z: spot.exit.z });
    await leave();
  }, 20000);

  it("a Wisp takes, drops and holds nothing", async () => {
    const { seats, server, player, press, leave, spawn } = await party(3);
    const a = seats[0]!;
    server.becomeWisp(player(a));
    server.spawnItem("lighter", spawn.x, spawn.z);
    press(a);
    a.room.send("hold", { what: "salt" });
    await pause(200);
    expect(server.items[0].owner).toBe("");
    expect(player(a).holding).toBe("");
    await leave();
  }, 20000);

  it("a meeting changes nothing in the bag, and lets nothing change; a vote out drops it all", async () => {
    const { seats, server, spawn, put, player, press, give, leave } = await party(4);
    const [a, b, c] = seats as [Seat, Seat, Seat];
    const kept = await give(b);
    const item = await give(a);
    const spot = marrowHotelGreybox.hidingSpots[0]!;
    player(a).hidingSpot = spot.id;
    server.startMeeting(b.id, null);
    press(c);
    b.room.send("dropItem", { id: kept.id });
    b.room.send("giveItem", { id: kept.id, to: c.id });
    b.room.send("hold", { what: kept.id });
    await pause(150);
    expect(kept.owner).toBe(b.id);
    expect(item.owner).toBe(a.id);
    expect(player(b).holding).toBe("");
    server.removedId = a.id;
    server.endMeeting();
    expect(player(a).health).toBe("dead");
    expect(item).toMatchObject({ owner: "", x: spot.exit.x, z: spot.exit.z });
    expect(kept.owner).toBe(b.id);
    put(c, spawn.x, spawn.z);
    await leave();
  }, 20000);

  it("leaving puts the items back where they first lay", async () => {
    const { seats, server, spawn, put, give, leave } = await party(3);
    const b = seats[1]!;
    const item = await give(b);
    put(b, spawn.x + 1, spawn.z);
    await b.room.leave();
    await waitFor(() => !server.state.players.has(b.id));
    expect(item).toMatchObject({ owner: "", x: spawn.x, z: spawn.z });
    await leave();
  }, 20000);

  it("a lost connection keeps the bag, and the returning player is told it again", async () => {
    const { seats, server, player, give, leave } = await party(3);
    const b = seats[1]!;
    const item = await give(b);
    b.room.send("hold", { what: item.id });
    await waitFor(() => player(b).holding === "lighter");
    const token = b.room.reconnectionToken;
    b.room.reconnection.enabled = false;
    b.room.connection.close(4010, "test drop");
    await waitFor(() => player(b).connected === false);
    expect(item.owner).toBe(b.id);
    const back = seat(await new Client(endpoint).reconnect(token));
    await waitFor(() => player(b).connected === true);
    // The game asks once it is listening, so the answer cannot be lost.
    back.room.send("bagRequest");
    await waitFor(() => back.bags.length > 0);
    expect(back.bags.at(-1)).toEqual({ items: [{ id: item.id, kind: "lighter" }], held: item.id });
    expect(server.items).toHaveLength(1);
    await back.room.leave();
    await leave();
  }, 20000);

  it("shows a take, a give and a drop to those near, and to nobody else", async () => {
    const { seats, server, spawn, put, player, press, give, leave } = await party(3);
    const [a, b, c] = seats as [Seat, Seat, Seat];
    put(c, spawn.x + config.bag.seeM + 2, spawn.z);
    const item = await give(a);
    const about = { by: a.id, id: item.id, kind: "lighter" };
    await waitFor(() => b.hands.length === 1);
    expect(b.hands[0]).toEqual({ ...about, move: "take", x: spawn.x, z: spawn.z, heightM: 0, to: "" });
    a.room.send("giveItem", { id: item.id, to: b.id });
    await waitFor(() => b.hands.length === 2);
    expect(b.hands[1]).toMatchObject({ ...about, move: "give", to: b.id });
    b.room.send("dropItem", { id: item.id });
    await waitFor(() => a.hands.length === 3);
    expect(a.hands[2]).toMatchObject({ by: b.id, move: "drop", id: item.id });
    // A relic and a jar of salt, the same way, whoever takes them (the possessed too: no role is in it).
    const relic = server.relics[0];
    Object.assign(relic, { status: "dropped", x: spawn.x, z: spawn.z });
    server.sims.get(b.id).role = "possessed";
    press(b);
    await waitFor(() => player(b).relic === relic.id);
    await waitFor(() => a.hands.length === 4);
    expect(a.hands[3]).toEqual({ by: b.id, move: "take", id: relic.id, kind: "relic", x: spawn.x, z: spawn.z, heightM: 0, to: "" });
    b.room.send("dropRelic");
    await waitFor(() => a.hands.length === 5);
    expect(a.hands[4]).toMatchObject({ by: b.id, move: "drop", kind: "relic" });
    const jar = marrowHotelGreybox.saltJars[0]!;
    server.items.length = 0;
    put(a, jar.x, jar.z);
    put(b, jar.x, jar.z);
    press(b);
    await waitFor(() => a.hands.length === 6);
    expect(a.hands[5]).toMatchObject({ by: b.id, move: "take", kind: "salt", id: jar.id, heightM: config.salt.jarHeightM });
    // A refused give shows nothing.
    const again = await give(a);
    await waitFor(() => b.hands.length === 7);
    a.room.send("giveItem", { id: again.id, to: c.id });
    await waitFor(() => a.refused.length === 1);
    await pause(100);
    expect(b.hands).toHaveLength(7);
    // Out of sight, nothing was told (until everyone moved to the jar).
    expect(c.hands.every((h) => h.x !== spawn.x || h.z !== spawn.z)).toBe(true);
    await leave();
  }, 20000);

  it("shows a camera at the eye only while it is in the hand", async () => {
    const { seats, server, player, leave } = await party(2);
    const [a, b] = seats as [Seat, Seat];
    b.room.send("raise", { up: true });
    b.room.send("raise");
    await pause(150);
    expect(player(b).holding).toBe("");
    b.room.send("hold", { what: "camera" });
    await waitFor(() => player(b).holding === "camera");
    b.room.send("raise", { up: true });
    await waitFor(() => a.room.state.players.get(b.id).holding === "cameraUp");
    b.room.send("raise", { up: false });
    await waitFor(() => player(b).holding === "camera");
    b.room.send("raise", { up: true });
    await waitFor(() => player(b).holding === "cameraUp");
    b.room.send("hold", { what: "salt" });
    await waitFor(() => player(b).holding === "salt");
    b.room.send("hold", { what: "camera" });
    await waitFor(() => player(b).holding === "camera");
    b.room.send("raise", { up: true });
    await waitFor(() => player(b).holding === "cameraUp");
    server.downPlayer(b.id);
    await waitFor(() => player(b).holding === "");
    expect(server.sims.get(b.id).raised).toBe(false);
    await leave();
  }, 20000);

  it("a rematch starts with no items, empty bags and empty hands", async () => {
    const { seats, server, player, give, leave } = await party(2);
    const a = seats[0]!;
    const item = await give(a);
    a.room.send("hold", { what: item.id });
    await waitFor(() => player(a).holding === "lighter");
    server.state.winner = "possessed";
    a.room.send("rematch");
    await waitFor(() => server.state.stage === "waiting");
    expect(server.items).toHaveLength(0);
    await waitFor(() => a.bags.at(-1)?.items.length === 0 && a.bags.at(-1)?.held === "");
    expect(player(a).holding).toBe("");
    await leave();
  }, 20000);
});
