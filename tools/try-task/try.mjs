// One player (or --friend: and a friend who shows it to you), no ghost, only the task tried (the letter unless a flag names another): its own server on its own port, then the game. Closes the server when the game closes.
import { spawn } from "node:child_process";
import { existsSync, openSync, readFileSync, rmSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
const here = dirname(fileURLToPath(import.meta.url)), port = 2577;
const up = () => fetch(`http://localhost:${port}/health`).then(r => r.ok, () => false);
let server;
if (await up()) console.log("Using the test server that is already running.");
else {
  console.log("Starting the test server...");
  const log = openSync(join(here, "server.log"), "w");
  server = spawn(process.execPath, [join(here, "server.mjs")], { cwd: here, env: { ...process.env, HAUNTED_DEBUG: "1", PORT: String(port) }, stdio: ["ignore", log, log] });
  let tries = 60;
  while (!(await up()) && tries--) await new Promise(r => setTimeout(r, 500));
  if (tries < 0) { console.log("The test server did not start. See server.log in this folder."); server.kill(); process.exit(1); }
}
const hands = process.argv.includes("--hands"), doll = process.argv.includes("--doll"), steps = process.argv.includes("--steps"), mirror = process.argv.includes("--mirror"), piano = process.argv.includes("--piano"), clock = process.argv.includes("--clock"), switchboard = process.argv.includes("--switchboard"), friend = hands || steps || process.argv.includes("--friend"), codeFile = join(here, "code.txt");
// The batch-one chores (GDD 26.18): where you stand to try one, where you watch a friend at it, and what you are given.
const chores = {
  trunk: { task: "task-trunk", item: "hammerNails", stand: { x: 121.6, z: 3.3 }, face: { yaw: -1.57, pitch: -0.35 }, watch: { x: 120.6, z: 4.7 }, watchFace: { yaw: -0.62, pitch: -0.25 },
    solo: "You stand at the trunk in the Staff Quarters with the hammer and nails in your bag. Press E: your hand takes the nails out and sets them on the lid. Hold the mouse button to lean on the lid, move the mouse up to raise the hammer, then down quickly to strike. When it scratches inside, wait for the heave to pass. A glancing blow bends a nail: pull it with the claw. Step away and come back if you like: what is nailed stays.",
    friend: "A friend nails the trunk shut in the Staff Quarters: sets the nails, drives them, bends one and pulls it, and holds on while the lid heaves. Again and again. Walk round them, watch and listen." },
  roses: { task: "task-roses", item: "bucket", stand: { x: -7.7, z: -6 }, face: { yaw: 1.57, pitch: -0.35 }, watch: { x: -6.8, z: -4.8 }, watchFace: { yaw: 0.64, pitch: -0.25 },
    solo: "You stand at the potting bench in the Garden Courtyard with the bucket in your hand. Press E: you set it under the pump. Hold the mouse button and move the mouse down and up to pump (it coughs until it catches; not too quickly). Then move the mouse with a button held to carry the bucket over a pot, and hold the RIGHT mouse button to pour: let go when the soil is soaked dark, or it runs over. Step away and come back if you like: what is watered stays.",
    friend: "A friend waters the dead roses in the Garden Courtyard: sets the bucket under the pump, pumps it full and pours on each pot in turn. Again and again. Walk round them, watch and listen." },
  furnace: { task: "task-boiler", item: "coalScuttle", stand: { x: 113.15, z: -20 }, face: { yaw: 1.57, pitch: -0.4 }, watch: { x: 114.3, z: -18.7 }, watchFace: { yaw: 0.72, pitch: -0.25 },
    solo: "You kneel at the boiler's furnace in the Laundry with a scuttle of coal in your hand. Press E. Hold the mouse button on the door's handle and move the mouse right to swing it open (stand back: a banked fire can blow back). Then hold the button and move the mouse up to tip the coal in, slowly, or it smothers the fire. Some nights one scuttle is enough; on others the fire needs a second, somewhere in the house: step away, fetch it and press E here again. Then push the door shut and turn the wheel hand over hand until the needle stays in the green.",
    friend: "A friend feeds the furnace in the Laundry: opens the door (the fire blows back) and tips a scuttle in; every other time the fire needs a second, which they fetch and tip too fast so it smothers; then they shut the door and turn the valve until the needle settles. Again and again. Walk round them, watch and listen." },
  fuses: { task: "task-fuses", item: "fuse", stand: { x: 22.0, z: -18.6 }, face: { yaw: -1.57, pitch: -0.1 }, watch: { x: 21.0, z: -17.2 }, watchFace: { yaw: -0.84, pitch: -0.12 },
    solo: "You stand at the lighting panel on the Service Room's east wall with a new fuse in your bag. Press E: you lay it in the panel's tray. One of the four fuses is burnt out. Hold the mouse button on the main switch's lever and move the mouse down to cut the power first (draw a fuse with the power on and it arcs: the ghost hears it). Hold a fuse and move the mouse down to draw it out: your hand holds it up to look at, a whole one goes back, the burnt one into your bag. Then hold the button on the empty clips: your hand takes the new fuse from the tray; move the mouse up to push it home. Put the lever up and the lamp comes on. Step away and come back if you like: what you have done stays.",
    friend: "A friend restores the power in the Service Room: every other time they forget the lever and a fuse arcs in their fingers; they pull the lever down, look at a whole fuse and put it back, bag the burnt one, push the new one home and put the power back on. Again and again. Walk round them, watch and listen." },
  safe: { task: "task-safe", item: "", stand: { x: 85.65, z: 10.4 }, face: { yaw: 3.14, pitch: -0.5 }, watch: { x: 86.6, z: 10.0 }, watchFace: { yaw: 2.38, pitch: -0.6 },
    solo: "You stand at the small iron safe in Guest Room 1. Its code is three numbers, each on a card in another room upstairs (the hint names the rooms; a new code and new rooms each night): go and read them first. Back at the safe press E and you kneel to it. Hold the mouse button on the dial and move the mouse right to turn it right: every number ticks; at a gate it double-clicks and gives under your fingers, but only the card says which gate is the one. Right to the first number, then turn back left to the second (the first wheel clunks as it catches), then right to the third. Hold the handle and move the mouse down: on the code the bolts draw; off it the handle jams with a clank the ghost hears and the wheels fall loose. Then keep pulling the handle down and the door swings open. Step away and come back if you like: the wheels you caught stay caught.",
    friend: "A friend opens the safe in Guest Room 1, kneeling at it: turns the dial right, left and right (every other time they turn past a number and the wheels fall loose, then try the handle off the code and it jams), then turns the handle and the door swings open. Again and again. Walk round them, watch and listen." },
  guest: { task: "task-guest", item: "", stand: { x: 84.6, z: -10.2 }, face: { yaw: 0.6, pitch: -0.05 }, watch: { x: 86.4, z: -9.0 }, watchFace: { yaw: 1.0, pitch: -0.1 },
    solo: "You stand in Guest Room 3. Press E: your hand takes your camera from the bag and raises it to your eye. Only through the camera a guest stands in the room, pale and see-through, watching you. Turn to it (it may be anywhere in the room), close enough, and hold still: it grows clearer and the lens clicks into focus. Then click: the flash, and the photograph is taken; it is gone, and stands somewhere else. Click before it is clear, or at nothing, and the plate is wasted and the ghost hears the flash. Three photographs; before the last it is not where you look, and it may come at you. None of your own camera's shots is spent. Step away and come back if you like: the photographs taken are kept.",
    friend: "A friend photographs the guest in Guest Room 3: they raise their camera to their eye, turn and hold still, and the flash goes off, three times (every other time one flash goes off too soon). You never see the guest: only they do, through their camera. Walk round them, watch and listen." },
};
const chore = Object.keys(chores).find(k => process.argv.includes("--" + k)), ch = chore && chores[chore];
// Step 6's frights (tasks-v2): where you stand, which way you face, and what is made to come at once (-scareNow).
const frights = {
  storm: { stand: { x: 0, z: -1 }, face: { yaw: 0, pitch: 0 }, now: "storm",
    text: "You stand in the Garden Courtyard in the rain. Lightning strikes every 12 seconds, near and far by turns: count to the thunder. Walk indoors (the doors north and south) and upstairs to the corridors' windows: the rain is muffled inside and louder by a door or window. The rain has its own volume in Options, Comfort." },
  bed: { stand: { x: 89.5, z: 5.3 }, face: { yaw: 0, pitch: -0.1 }, now: "bed",
    text: "You stand just inside Guest Room 1, the bed behind you. Turn round: someone lies under the sheet. Go close and it breathes. Look away for a moment, then back." },
  picture: { stand: { x: -4.2, z: 8 }, face: { yaw: 3.14, pitch: 0 }, now: "picture",
    text: "You stand in the Main Hall with a portrait behind you. Turn round and look at it, stepping from side to side: its eyes follow you. Look away for a moment, then back." },
  lunge: { stand: { x: -4.2, z: 9 }, face: { yaw: 3.14, pitch: 0 }, now: "lunge",
    text: "You stand in the Main Hall with a portrait behind you. Turn round, walk up close to it and look at its face." },
  shadow: { stand: { x: 96, z: 3 }, face: { yaw: 1.57, pitch: 0 }, now: "shadow", dark: true,
    text: "You stand in the Upper Corridor with your torch off. Turn round and look down the corridor: someone stands in a far doorway, two pale eyes in the dark. Then switch your torch on (F) and shine it on him, walk toward him, or look away." },
};
const fright = Object.keys(frights).find(k => process.argv.includes("--" + k)), fr = fright && frights[fright];
if (fr) console.log(fr.text);
else if (ch) console.log(friend ? ch.friend : ch.solo);
else if (hands) console.log("A friend shows you every movement of the hands in the Library, again and again, with another friend who is given things: picking up, bag, giving, starting at a flash, dropping, camera, salt, relic, turning. Walk round them and watch.");
else if (doll) console.log("You are by the cradle in the Nursery. Look away, walk round it and look again. Stay near for about a minute: the cradle rocks by itself. Walk, then stand still: boards crack only when you walk.");
else if (steps) console.log("A friend walks to and fro near you in the Library, crouched every third time. Listen: their steps should be easy to hear, and quieter crouched.");
else if (mirror && friend) console.log("A friend wipes the mirror in the Bridal Suite: half of it, then steps away, comes back, starts at something in the glass, and finishes it. Again and again. Walk round them and watch.");
else if (mirror) console.log("You stand before the mirror in the Bridal Suite. Press E, hold the left button and move the mouse to wipe. Step away and come back if you like: what you wiped stays. Once it is about half clean, something always happens in the glass here (in a real night only sometimes).");
else if (piano && friend) console.log("A friend plays the piano in the Ballroom: two rounds with one wrong key, steps away, comes back and finishes. Again and again. Walk round them, watch and listen.");
else if (clock && friend) console.log("A friend winds the grandfather clock in the Main Hall: opens its door, winds it, steps away, comes back, finishes winding and sets the hands. Again and again. Walk round them, watch and listen.");
else if (switchboard && friend) console.log("A friend works the switchboard in Reception: clips the operator's notes up, takes a plug to the wrong jack (it sparks), plugs two cables home, steps away, comes back and plugs the other two; the calls go through and they pull the cords. Again and again. Walk round them, watch and listen.");
else if (switchboard) console.log("You stand at the switchboard in Reception with the operator's notes in your bag. Press E: your hand clips the notes to the board. Point at a plug in the desk, hold the left button, move the mouse to the number the notes give its colour and keep holding while your hand pushes it home. A wrong jack sparks. Step away and come back if you like: what is plugged in stays.");
else if (clock) console.log("You stand before the grandfather clock in the Main Hall with its winding key in your bag. Press E. Hold the left button and move the mouse right to wind; then move the minute hand with the mouse to the time on your clue and let go. Step away and come back if you like: what you wound stays.");
else if (piano) console.log("You stand before the piano in the Ballroom. Press E. The piano plays a tune by itself: listen and watch. Then look along the keys to move your hand, and click to press the same keys. Step away and come back if you like: the rounds you have played stay.");
else if (friend) console.log("A friend shows you the letter in the Library, again and again. Walk round them and watch. The first time starts in a few seconds.");
else {
console.log("The lighter is in one of five places: the desk in the back office behind the Reception, the Front Corridor side table, the West Corridor bench,");
console.log("the Ballroom refreshments table, or the Service Room workbench. The letter hangs in the Library fireplace.");
}
console.log("Starting the game. Press Alt+F4 in the game to finish; this window then closes by itself.");
rmSync(codeFile, { force: true });
const game = spawn(join(here, "game", "Haunted Lobby.exe"), ["-monitor", "1", "-screen-fullscreen", "1", "-screen-width", "1920", "-screen-height", "1080", "-server", `ws://localhost:${port}`, "-nightUi", "-create", "-name", "Player", "-tryTask", ch ? ch.task : mirror ? "task-mirror" : piano ? "task-piano" : clock ? "task-clock" : switchboard ? "task-switchboard" : "task-letter", "-startWith", hands ? "3" : friend ? "2" : "1", "-logFile", join(here, "game.log"), ...(doll ? ["-debugAtNight", "0.5", JSON.stringify({ teleport: { x: 103, z: 13.4 } }), "-sendAtNight", "1", "_face", JSON.stringify({ yaw: 0, pitch: -0.45 })] : []), ...(mirror && !friend ? ["-debugAtNight", "0.5", JSON.stringify({ teleport: { x: 98.2, z: 12 } }), "-sendAtNight", "1", "_face", JSON.stringify({ yaw: -1.57, pitch: -0.05 })] : []), ...(piano && !friend ? ["-debugAtNight", "0.5", JSON.stringify({ teleport: { x: -21.35, z: -13 } }), "-sendAtNight", "1", "_face", JSON.stringify({ yaw: 1.57, pitch: -0.3 })] : []), ...(clock && !friend ? ["-debugAtNight", "0.5", JSON.stringify({ teleport: { x: -0.1, z: 16.9 } }), "-sendAtNight", "1", "_face", JSON.stringify({ yaw: 3.14, pitch: 0.1 }), "-sendAtNight", "1.2", "debug", JSON.stringify({ spawnItem: "windingKey" }), "-sendAtNight", "1.8", "use", JSON.stringify({ down: true }), "-sendAtNight", "2", "use", JSON.stringify({ down: false })] : []), ...(switchboard && !friend ? ["-debugAtNight", "0.5", JSON.stringify({ teleport: { x: -21.25, z: 14 } }), "-sendAtNight", "1", "_face", JSON.stringify({ yaw: 1.57, pitch: -0.25 }), "-sendAtNight", "1.2", "debug", JSON.stringify({ spawnItem: "operatorNotes" }), "-sendAtNight", "1.8", "use", JSON.stringify({ down: true }), "-sendAtNight", "2", "use", JSON.stringify({ down: false })] : []), ...(ch && !friend ? ["-debugAtNight", "0.5", JSON.stringify({ teleport: ch.stand }), "-sendAtNight", "1", "_face", JSON.stringify(ch.face), ...(ch.item ? ["-sendAtNight", "1.2", "debug", JSON.stringify({ spawnItem: ch.item })] : []), "-sendAtNight", "1.8", "use", JSON.stringify({ down: true }), "-sendAtNight", "2", "use", JSON.stringify({ down: false })] : []), ...(fr ? ["-scares", "all", "-scareNow", fr.now, "-debugAtNight", "0.5", JSON.stringify({ teleport: fr.stand }), "-sendAtNight", "1", "_face", JSON.stringify(fr.face), ...(fr.dark ? ["-sendAtNight", "1.2", "flashlight", "{}"] : [])] : []), ...(friend ? ["-codeFile", codeFile, "-debugAtNight", "0.5", JSON.stringify({ teleport: ch ? ch.watch : mirror ? { x: 98.2, z: 13.4 } : piano ? { x: -20.9, z: -11.9 } : clock ? { x: 1.3, z: 16.9 } : switchboard ? { x: -20.6, z: 15.4 } : { x: -18.7, z: -2.5 } }), "-sendAtNight", "1", "_face", JSON.stringify(ch ? ch.watchFace : mirror ? { yaw: -0.6, pitch: -0.12 } : piano ? { yaw: 0.85, pitch: -0.25 } : clock ? { yaw: 2.3, pitch: 0.12 } : switchboard ? { yaw: 0.85, pitch: -0.15 } : { yaw: 2.3, pitch: -0.25 })] : []), ...process.argv.slice(2).filter(a => !["--friend", "--hands", "--doll", "--steps", "--mirror", "--piano", "--clock", "--switchboard", ...Object.keys(chores).map(k => "--" + k), ...Object.keys(frights).map(k => "--" + k)].includes(a))], { stdio: "ignore" });
let helper, partner;
if (friend) {
  const wait = setInterval(() => {
    const code = existsSync(codeFile) ? readFileSync(codeFile, "utf8").trim() : "";
    if (!code) return;
    clearInterval(wait);
    const log = openSync(join(here, "friend.log"), "w");
    const show = more => spawn(process.execPath, [join(here, "friend.mjs")], { cwd: here, env: { ...process.env, FRIEND_SERVER: `ws://localhost:${port}`, FRIEND_ROOM: code, ...more }, stdio: ["ignore", log, log] });
    helper = show(ch ? { FRIEND_SHOW: chore } : hands ? { FRIEND_SHOW: "hands" } : mirror ? { FRIEND_SHOW: "mirror" } : piano ? { FRIEND_SHOW: "piano" } : clock ? { FRIEND_SHOW: "clock" } : switchboard ? { FRIEND_SHOW: "switchboard" } : steps ? { FRIEND_SHOW: "walk" } : {});
    if (hands) setTimeout(() => partner = show({ FRIEND_ROLE: "partner" }), 2000);
  }, 500);
}
const stop = code => { helper?.kill(); partner?.kill(); server?.kill(); process.exit(code); };
game.on("exit", () => stop(0));
game.on("error", e => { console.log("The game did not start: " + e.message); stop(1); });
process.on("SIGINT", () => stop(0));
process.on("SIGHUP", () => stop(0));
