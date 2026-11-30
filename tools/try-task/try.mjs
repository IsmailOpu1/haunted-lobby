// One player, no ghost, only the new letter task: its own server on its own port, then the game. Closes the server when the game closes.
import { spawn } from "node:child_process";
import { openSync } from "node:fs";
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
console.log("The lighter is in one of five places: the desk in the back office behind the Reception, the Front Corridor side table, the West Corridor bench,");
console.log("the Ballroom refreshments table, or the Service Room workbench. The letter hangs in the Library fireplace.");
console.log("Starting the game. Press Alt+F4 in the game to finish; this window then closes by itself.");
const game = spawn(join(here, "game", "Haunted Lobby.exe"), ["-monitor", "1", "-screen-fullscreen", "1", "-screen-width", "1920", "-screen-height", "1080", "-server", `ws://localhost:${port}`, "-nightUi", "-create", "-name", "Player", "-tryTask", "task-letter", "-startWith", "1", "-logFile", join(here, "game.log"), ...process.argv.slice(2)], { stdio: "ignore" });
const stop = code => { server?.kill(); process.exit(code); };
game.on("exit", () => stop(0));
game.on("error", e => { console.log("The game did not start: " + e.message); stop(1); });
process.on("SIGINT", () => stop(0));
process.on("SIGHUP", () => stop(0));
