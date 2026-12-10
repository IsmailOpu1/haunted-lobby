# Plan: the 16 tasks, the inventory, and the hotel coming alive

**Status: awaiting the owner's go-ahead. Updated 2026-11-29 with the owner's answers (section 9). Built: step 1 (the bag) and step 3 (T3, for trying only: it is in no real night). Step 2 (Practice) is skipped for now; GDD 26.18 says how tasks are tried instead.**

Source: the owner's PDF "Game Development Tasks & Environmental Improvements" (2026-11-29). It
replaces part 1 (tasks) of `fun-tasks.md`. Parts 2 to 5 of that plan (random clues, players' names,
ancient relics, exorcism) are not in the PDF; they stay queued after this work.

"The owner's" marks what the PDF or the owner's messages say. "Default" marks Claude's choice
where they say nothing; the owner can change any of them. All numbers go in `shared/src/config.ts`.

## 1. The task list: 16

| # | Code | Task | Station | Fetch first (a random one of several places) | Owner's note |
|---|---|---|---|---|---|
| 1 | T1+E6 | Wake the clock | Main Hall | winding key | better animation and motion |
| 2 | T2+E8 | Fix the switchboard | Reception | operator's notes | better animation and motion |
| 3 | T3+new | Burn the cursed letter | Library | **a lighter** (replaces the match) | everything stays in the inventory |
| 4 | T4 | Tune the piano | Ballroom | nothing (no errand) | top animation and motion |
| 5 | T5+E7 | Water the dead roses | Garden Courtyard | bucket, filled at the pump | top, natural motion |
| 6 | T10 | Clean the mirror | Bridal Suite | nothing | better wiping; a better jumpscare |
| 7 | T13+S2 | Hold the trunk shut | Staff Quarters | hammer and nails | top animation |
| 8 | T14+E3 | Feed the furnace, then the valve | Laundry | 2 buckets of coal | AAA |
| 9 | N7 | The guest who isn't there | Guest Room 3 (default) | nothing: your camera | top notch; camera in the inventory |
| 10 | N3 | The phone that rings | Upper Corridor (default) | nothing | must be of use in the game |
| 11 | W2 | Repair the servants' bells | Kitchen, where the bell board hangs (default) | wire | AAA |
| 12 | W5 | Tune the spirit radio | Guest Room 2 (default); aerial in the Guest Corridor just outside | nothing | AAA |
| 13 | W6 | Rebuild the guest register | Restaurant (default) | 4 torn pages | better everything |
| 14 | W7 | Trap the lost soul | **see conflict 1** | bottle (in the same room) | better everything |
| 15 | E1 | Restore the power | Service Room, its east wall by the sink (default) | a fuse | a solo task |
| 16 | E4 | Open the safe | Guest Room 1, a small iron safe on the floor (default) | the code, in parts (see below) | a solo task |

- **Delete as a task** (T6 candelabra, T7 stove, T8 shutters, T11 cradle): the objects stay as scenery.
- **Delete** (T9 portraits, T12 bedsheets): the task objects go; the rooms keep furniture that fits.
- **E1 and E4** were missing from the PDF; the owner added them back (2026-11-29). **E5 gramophone is out.**
- **All 16 can be finished by one player.** Only N3 and W5 go faster with a friend (conflict 5).
- **E4 is solo now:** no friend reads the code. Its digits are hidden in different rooms, new places and
  a new code each night; you find them, then turn the dial by ear (default).
- **E1 is not the blackout's fuse box.** It is a second panel, so E never has two meanings. No wall of
  the fuse room is 3.5 m from its door, wardrobe and the blackout's box at once, so it hangs on the Service
  Room's east wall by the sink (2026-12-09). The blackout's box and its rules stay as they are.
- A finished task fills the bar (the owner's definition). With several steps, only the last counts.

## 2. Conflicts found, and the default for each

1. **The basement is locked.** W7's Wine Cellar and the Storage are behind the relic door, and GDD 9
   says tasks are never in the basement. Claude's mistake when proposing them. **Decided (the owner
   left it to Claude):** W7 moves to the luggage room, the small back room of Reception where guests'
   suitcases are kept: dark, crowded, good for hiding something; coal, hammer and nails lie on the ground or upper floor.
2. **Clues.** Who the ghost was is found from three tasks: mirror, switchboard, portraits. Portraits
   is deleted. **Default:** W6's rebuilt register is the third clue, readable by all. Alter a clue
   works on it as on the others. The clue and map tests change with it.
3. **One task per room.** Players get tasks in different rooms, and three were in Reception. They
   are spread out as in the table. Only the switchboard and W7 share it, so nobody holds both.
4. **Errands need memory.** Today walking away from a task loses it. **Default:** the server keeps
   each delivered item and finished step; only the hands-on step under way restarts.
5. **Two-player tasks must not block the night**, nor a solo test. N3: the number is dialled at
   another phone, by a friend you tell, or by you if you run there. W5: the aerial keeps its
   position, so one person can do both ends, slowly. A partner is faster, never required. Voices carry
   15 m (25 m shouted): W5's aerial is within that, and N3's second phone must be too.
6. **Lost items.** Downed, dead or voted out: your errand items drop where you are. Leaving the
   game: they return to where they lay. A Wisp touches nothing but tasks (GDD 17), so it needs no
   item and only does the hands-on step.
7. **The possessed's fake errands** need real items too, or having none would expose them. Items
   spawn for every dealt task and look the same. Whose task an item is for stays private.
8. **N7 and the camera.** A match has 1 shot each (setting: 0 to 3), and spending it would cost the
   team its proof. **Default:** N7 has its own plate, takes no shot, and works with shots at 0.
9. **N7's guest** shows only in the viewfinder, only to that player, and never looks like the ghost.
10. **Length.** Tasks are set to 10 to 20 s; an errand is meant to take 40 to 60 s with the walk. 3 each
    stays the default until Practice gives real times; then 2 or 3 is decided from them.
11. **8 players** are dealt 24 tasks from 16, so some are dealt twice, each with its own items and
    progress. A visible task goes to one player only, as now (GDD 9).
12. **Hoarding.** Anyone can pick up any errand item, so the possessed could keep your key for good.
    **Default:** an item not delivered for a while returns to a place. The cursed copy (GDD 26.17)
    comes after the 16 are fun.

## 3. The inventory (the owner's: one big bag for everything)

The owner: "some big space", with room to grow for later features and maps. Salt, camera and its film,
fetched things **and the relic** all go in it.

- **15 slots** (the owner's; 3 rows of 5, default). **The bottom row of 5 is always on the screen.** Pressing the
  bag key (I; B is taken) slides the other two rows up from it; pressing it again slides them down. Esc
  or being hit also closes it (default). The game does not pause: the ghost can come.
- The number keys 1 to 5 and the wheel choose from the bottom row. Drag things between slots while it is open.
- The chosen thing is **seen in your hand**, and by others. E picks up, G drops, left click uses. Beside
  a friend, a key gives them the item (default).
- **Built to grow:** an item is data (name, picture, model, stack size, slots, weight, what it does), so a
  new item or map needs no new inventory code.
- **A big bag must not make it easy** (default, keeps GDD 10): **one relic at a time**, it still slows you 15%
  and lets the ghost hear you from farther, it shows on Tab, and it still drops when you are downed.
  It also glows through the bag, so the possessed cannot hide one unseen.
- **Too heavy for the bag:** the water bucket and the coal buckets are carried in both hands. The bucket
  spills if you run; coal slows you.
- The server owns every item and its place. Others learn only what they can see in a hand, on the
  floor or on Tab; the bag's contents go to its owner as a private message.

## 4. Usefulness (the owner's: "use of work in the game")

The owner asked for this on N3. W2, W5 and W6 were proposed with one. Every task fills the bar
first; the extras come second and are tuned in Practice.

| Task | Extra | Guard |
|---|---|---|
| N3 phone | the caller names the room of one hidden relic | told only to whoever finishes the call |
| W2 bells | once, for a short time, the board rings for the room the ghost enters | section 4.1 |
| W5 radio | once, a voice in the static says the room the ghost is in | section 4.1 |
| W6 register | the third clue (conflict 2) | Alter a clue works on it |

A possessed player's fake task gives no true extra. It looks and sounds the same but says something
false, so silence never exposes them. Anyone near hears that lie too, which can catch them later. W6 is never dealt to them, as with every clue task (GDD 26.13).

### 4.1 W2 and W5: useful, but tricky (the owner's: "not that easier")

**Only players near hear it** (the owner's). The server sends it only to players on the same floor within a
config distance, in that room or the corridor beside it. Everyone else gets nothing, so you must be told,
and the one telling you may be lying. The possessed hear it too if they stand there.

**W2, step by step** (default numbers, in config, tuned in Practice; 60 to 90 s)

1. Fetch the coil of wire. Use it at the bell board in the Kitchen: 6 bells, each with a room's name; 4 are dead.
2. Four cut wires hang there, all alike. Pull one: somewhere on the board a bell **trembles** for a moment.
   The draught makes another tremble too; the real one moves in time with your pull, so pull twice.
3. Bring that wire to its bell and twist the joint 3 turns. Each joint gives one soft ring (the ghost hears a little).
4. A wrong bell: the spring snaps, a loud clang (the ghost hears), and your last good joint comes undone.
5. All 4 joined: pull the master cord. Every bell shakes once. **The task is done; the bar fills.**

**What it does:** for 30 s the board is alive. The bell of the room the ghost is in moves and rings, and changes
as it moves. Players in the Kitchen or the East Corridor by its door hear it, but **the room's name is read
only on the board**. On another floor or in a corridor the bell marked with that floor rings. Each joint is kept if you leave.

**W5, step by step** (the same; 60 to 90 s)

1. Switch on the old radio in Guest Room 2. Static (the ghost hears it within a few metres while you work).
2. Turn the dial: three voices hide in it and drift slowly. **Knock on the wood twice; only the true one knocks back.**
3. Found it: it is too faint. Go to the aerial in the Guest Corridor and turn it until the hum is purest. One
   player turns while the other listens and says "more, more, stop"; alone, you turn, go back and listen.
4. Back at the dial: follow the drift and hold the true voice for 6 s. Lose it and the 6 s start again.
5. A false voice held for 6 s: the radio screams, the ghost hears it, and the aerial spins round.
6. Held: the static stops dead. **The task is done; the bar fills.** The aerial and the found voice are kept if you leave.

**The radio's controls** (the owner's: a round dial with a linear frequency scale; all real parts of the radio in
the 3D room, no 2D window). Numbers are defaults.

- **Big round knob** (grab and turn): a red needle slides along a straight, lit glass scale marked 530 to 1600 kHz. It has
  weight: spin it and it coasts; the string drive makes the needle lag a little.
- **Small knob, fine tuning:** the big one finds a voice, the small one locks it.
- **Round signal meter:** its needle swings up as you near any voice, true or false, and trembles in the static. It
  says how strong, never which is true: only the knock tells that.
- **The sound is live:** static, whistles that slide down in pitch as you near a voice, then words through the
  noise. The sound and the meter come from the same signal, so you can tune by ear, by eye or both.
- The three voices sit at new frequencies every night and drift. The aerial sets how high the meter can go.
- The scale's light flickers as the ghost comes near (not in Photosensitive mode, where it dims slowly).

**What it does:** after a second of silence a dead voice says, once, the room where the ghost was 5 s ago. Only
players in Guest Room 2 or that part of the Guest Corridor hear it. There is no text or replay (subtitles,
if on, show only to those same players).

**Both:** in a hunt they stay silent and speak when it ends. A possessed player's fake one ends the same
way but names a room the ghost is not in.

Since these take longer, nobody is dealt both (default).

## 5. What "AAA" means here: a checklist per task

A task passes only when all are true:

1. Your own hands are visible, gripping the real part (not floating near it).
2. Nothing snaps: each move has anticipation, weight and follow-through.
3. Things react: ropes swing, cloth folds, water moves, metal shakes, dust falls.
4. Every contact has its sound, in time with the motion.
5. It can go wrong, and going wrong is animated too.
6. Others see you do it, with a matching body animation.
7. The scare, if it has one, builds up and releases, and is not the same each time.
8. Smooth on Low; safe in Photosensitive mode.
9. The owner rates it 4 or 5 out of 5 in Practice.

**Honest limit:** no artist, no motion capture, free assets only. Scripted Blender, procedural motion
(springs, inverse kinematics) and free Mixamo clips can look polished; a big studio's hand-made
animation is out of reach. The owner's rating decides when a task is good enough.

## 5.1 The movements: one system for every task (owner, 2026-11-30: "we need every movement")

**Status: M1 is built, and the owner has seen it (2026-11-30: "it's good", "it's workable"); M2 is built and waits for the owner to see it; M3 not started.** The owner wants every fetch, hold and work movement smooth, and
friends to see which task you are doing. Rule 6 of section 5 already asked for it; T3 missed it.

**How it works** (default). Both views come from one description of the work: the grip, the point in
the room the hand works at, how far the movement has come, and what is held. First person draws it close up. Friends' bodies
play the walking clips for the legs; after them the spine, head, shoulders, elbows, wrists and fingers
are moved to the same hands (inverse kinematics; the hook is `CharacterBody.AfterAnimation`, and all
characters have the bones). The aim is that a movement is made once for both views. **M1 was to prove or disprove that:** the grips were
made on the right hand and mirrored, and the first-person hand sits where the screen needs it, not where an arm reaches.

- The game sends its hands a few times a second (as `taskLook` does now), only to players near enough to
  see; the server checks every value's range. It is a look: it decides nothing.
- The possessed send the same thing the same way, so a fake task cannot be told from a real one.
- Anything fast (a hammer blow, a strike) is sent as "a blow now", not as points, or it would look jerky.
- The reach is limited to what the arm can do. A hand that cannot reach makes the body lean, then kneel.
- Downed, dead, hiding, hit or in a meeting: the arms let go, smoothly.

**The kit** (each made once; M1's joint limits, step-in and kneel are look only and are named constants in `BodyPose.cs` and `RemotePlayers.cs`, not gameplay numbers)

| # | Movement | Used by |
|---|---|---|
| **A. Always** | | |
| A1 | torch in the right hand, pointing where you look | everyone, all night |
| A2 | head and back follow where you look | everyone |
| A3 | blend with stand, walk, run, crouch; feet step when turning on the spot | everyone |
| A4 | start, stop and let go smoothly, from any movement to any other | everyone |
| **B. Fetch and carry** | | |
| B1 | reach and take: from a table, from the floor, from a high place | every fetched thing |
| B2 | hold a small thing in one hand (its own grip) | key, notes, lighter, hammer, wire, pages, bottle, fuse |
| B3 | carry a heavy thing in both hands, body leaning back, slower steps | water bucket, coal buckets (made with T5 and T14) |
| B4 | put down, drop, hand to a friend (the friend's hand comes out too) | every fetched thing |
| B5 | put in the bag, take out of the bag | every bag thing |
| B6 | raise the camera and shoot; pour salt | camera, salt, N7 |
| **C. Work** | | |
| C1 | turn a small thing with the fingers | clock key, radio knobs, safe dial, wire joints, tuning pin |
| C2 | turn a wheel or crank round and round, hand over hand | laundry valve, pump, aerial |
| C3 | hold a flame or tool steady at a spot | letter |
| C4 | strike, flick | lighter, knock on the radio |
| C5 | swing and hit | hammer and nails |
| C6 | wipe in strokes and circles | mirror |
| C7 | push and hold with the body's weight | trunk lid |
| C8 | pull: a lever, a cord, a wire, a door | power, bells, furnace door, safe door |
| C9 | plug in and pull out | switchboard, fuse |
| C10 | press with single fingers | piano, phone dial |
| C11 | pour and throw | roses, coal |
| C12 | hold to the ear | phone |
| C13 | lay and slide flat things | register pages |
| C14 | hold open and close on something | bottle |
| **D. Body** | | |
| D1 | lean in, reach up, kneel at something low | fireplace, trunk, furnace, safe, roses |
| D2 | flinch, recoil, shield the eyes | every task going wrong, every scare |

**What each task is made of**

| Task | Movements |
|---|---|
| T1 clock | B1 B2 C1 D1 |
| T2 switchboard | B1 B2 C9 C8 |
| T3 letter | B1 B2 C4 C3 D1 |
| T4 piano | C10 |
| T5 roses | B1 B3 C2 C11 D1 |
| T10 mirror | C6 D2 |
| T13 trunk | B1 B2 C7 C5 D1 |
| T14 furnace | B1 B3 C8 C11 C2 D1 D2 |
| N7 guest | B6 D2 |
| N3 phone | B1 C12 C10 |
| W2 bells | B1 B2 C8 C1 |
| W5 radio | C1 C4 C2 D1 |
| W6 register | B1 B2 C13 |
| W7 soul | B1 B2 C14 D2 |
| E1 power | B1 B2 C9 C8 |
| E4 safe | C1 C8 D1 |

**Order** (default: M1 finishes T3, so it comes before its rating; M2 is only things that exist already, so the gate on new tasks is kept)

| Step | What | Done when |
|---|---|---|
| **M1** | the system itself, with A1, A2, A4, B2, C3, C4, D1: the torch and the letter | the owner sees a friend burn the letter with their own arm, and likes it |
| **M2** | the rest of A and B for what exists: the lighter fetched, given and dropped, the camera, salt, the relic placed; D2 | the owner sees each one |
| **M3** | the work movements C, each made with the first task that needs it (section 8, steps 5 and 7) | that task is rated |

**M1, what was found** (try it: `E:/HauntedLobby/try/Watch a friend.cmd`)

- One movement for both views was **disproved for the arm, kept for the work**: the friend's hand has its own grips and its own arm, but follows the same work (where the worker looks, the sway, the lid, each strike, the heat). So a friend's flame is where the worker's is.
- Joint limits come before the target: an arm that cannot reach stops short, it never bends wrong. The body is drawn stepping to the right distance and kneels at low work. Only the look: nobody is moved by it.
- At work the torch and its light are held on the work, and the beam is dimmed as your own beam is close up.
- Things that belong to a character and sit in a hand (glass, toolbox, notebook, bag, lantern) are gone for good (owner, 2026-11-30).
- Checked by `engine/Assets/Editor/BodyCheck.cs` (joint limits, hands in the body or hair, jumps, reach): all characters, both qualities. It is first shown that the check fails on wrong bodies.
- Left as they are: at a look straight up or down the torch model stops short by up to 37 degrees (the light does not); salt, camera and relic still float until M2.

**M2, as decided (2026-11-30, the owner: "Yes, start M2")**

- The server tells those within `bag.seeM` what a hand did: `handMove` (take, drop, give; a fetched item, salt, a relic). The thing changes hands at once, as before; what is seen comes after it. Nothing about roles is in it.
- A camera at the eye is `holding: "cameraUp"` (new client message `raise`). Pouring salt and placing a relic were already in the state (`action`).
- B1 and B5: the drawn hand goes to where the thing lay (the body leans, or kneels for the floor), takes it, and puts it in the bag at the hip; taking it out comes from there. An arm that cannot reach stops short, and someone who walks on lets go of the movement.
- Everything is in the left hand: the torch stays in the right. B3 (heavy things in both hands) comes with T5 and T14.
- The grips for camera, salt and relic are made in Blender for each character (`tools/art/blender/build_thing_grips.py`; the owner's idea, 2026-11-30), by the search that made the hand's other grips. A new thing without one gets the checked lighter grip closed onto its own shape until it has.
- D2, the flinch: only from what everyone near is told (a hunt, a slammed door, a flash in the face, a botched noisy task), worked out by each viewer for every body alike. The possessed flinch the same.
- A3: the feet stay and step round when a body turns on the spot.

**M2, what was found** (try it: `E:/HauntedLobby/try/Watch the hands.cmd`)

- The owner caught the elbow standing out to the side with the camera, salt and relic. The checker had been loosened there; it now has a limit for it ("forearm out to the side").
- White clothes glared close up, mostly in someone else's torch: every torch now dims near a person, and the nurse, journalist and caretaker are drawn darker near the eye.
- The "hole" when kneeling was two faults. The detective's skin and clothes were drawn as if see-through, so the far arm and the trousers showed through the shirt; they are solid now. The mechanic's trousers came through the vest; the part that is never seen is left out (full quality only).
- Left: the relic is still a plain block (older item, the ancient relics); B3 comes with T5 and T14; the Low copy of the mechanic keeps its trouser top; in the game the flinch was seen at a flash, the hunt and the slammed door (same movement) only in the body checker.
- Taking from a table and from high up was seen only in the checker's pictures; the game's try-it copy shows the floor. Two limits are loosened for one character each: the photographer's forearm out to the side (18 instead of 12 degrees: a broad body) and the priest's raised camera (5 degrees more).
- 8 players in the Library: about 75 frames a second, as before M2.
- Every movement was recorded from the game and measured on the real meshes in Blender, High and Low (`tools/art/blender/check_movements.py`, 2026-12-01). Before: about 150 places deeper than 10 mm, up to 57. Arms now keep out of the body and the thighs (`BodyShape.cs`). After, on High: 65 places, up to 37 mm, all forearms by the elbow against the side or a thigh; about fifteen pictures over most kinds of movement were looked at and look natural. On Low 30, some of them hands; the nurse's 60 mm reading and the detective's hand show nothing wrong in the picture (the Low meshes are open there). A stiffer setting earlier the same night measured only 15 places, 28 mm; it was given up because it pushed forearms out to the side and the torch off the look, past the limits kept since the owner's note on the elbow. The hand no longer snaps when it changes things on High; on the Low detective about 5 cm of it is left. Left: the hand starts fast (about 6 cm in a thirtieth of a second) when taking a relic from the floor (priest, journalist, caretaker).

The tasks that stay old until their rework get a plain reach toward the station, so no one ever stands with
idle arms.

**Checks for each movement:** all 8 characters, High and Low; from the front, side and back; standing,
walking and crouching; two copies with 150 ms of lag; every joint within human limits (measured); no hand
or tool inside the body; 8 players at once, measured for speed.

**How the owner sees it:** a try-it copy with a **friend who does the movement in front of you**, so one person can judge
what friends see without a second player.

## 6. The environment (the owner's six)

| # | Wanted | How (default) | Care |
|---|---|---|---|
| 1 | Rain and storm: felt inside, seen in the courtyard | rain, splashes and wet ground in the courtyard; rain and lightning at the windows; muffled rain inside, louder near windows; thunder after the flash | the old drone gave headaches over a night (GDD 26): quiet indoors, its own volume slider, footsteps stay clear. Flashes soften in Photosensitive mode |
| 2 | S1, the bed that breathes, as a jumpscare | sometimes, within about 2 m of a guest bed: a shape breathes under the sheet; look away and back and it sits up, or is gone | rare; a bed never repeats in a night |
| 3 | Pictures that move or watch | eyes follow; a head turns when you look away; rarely a face lunges | as 2 |
| 4 | A scary doll in the Nursery cradle, not a baby | a cracked porcelain doll that faces you each time you come back; the cradle rocks by itself | replaces the baby and its cry |
| 5 | Wood cracks when you walk, not when idle; nearby friends' footsteps heard | today's creaks run on a 12 to 35 s timer whatever you do: they move to your own steps, at random. The distant phantom steps also play while idle: they stop too (default). Friends' steps **are already in the code**: test with two copies why they are not heard, then fix that | |
| 6 | Sometimes a shadow seems to watch | a still dark figure at a far doorway, gone when lit or approached | never shaped like the ghost |

**Rules for every scare** (default): only one player sees it and the server is not told, so it gives
nothing away. Never in a hunt, the silence before one, or a meeting. A minimum gap between any two.
A setting for fewer or none. The real ghost stays the thing to fear.

**Rows 4 and 5 built 2026-12-01.** The numbers are in config (`house`, `scares`). Friends' steps were
always played, but at about a fifth of what is heard across a room; the code was right, the loudness
was not. "Fewer" and "none" are in the options under "Small scares". Rows 1, 2, 3 and 6 are step 6. Try it: `E:/HauntedLobby/try/Meet the doll.cmd` and `Hear a friend.cmd`.

**Rows 1, 2, 3 and 6 built 2026-12-09 (step 6).** Numbers in config (`storm`, `scares.bed`, `scares.pictures`,
`scares.shadow`); the rules in `engine/Assets/Scripts/Sim/ScareLogic.cs`, checked by `engine/Tools/ScaresCheck.cs`;
the decisions in GDD 26.18. The storm is the same for everyone (from the room's code and the night clock), so
nothing is sent; its flash on the baked courtyard is URP patch 11. Made by script: the sheet over the sleeper
(`build_bed_shape.py`, cloth simulation), the portraits (`build_portraits.py`, from the players' models in period
clothes, painted over), the watcher (`build_watcher.py`); every sound is synthesised. Try it in `E:/HauntedLobby/try`:
`See the storm.cmd`, `Meet the breathing bed.cmd`, `Meet the watching portrait.cmd`, `Meet the face in the
portrait.cmd`, `Meet the shadow.cmd` (each forces its fright to come at once).

## 7. Practice, and only approved tasks in real nights

- **Practice Tasks** in the menu: choose one task, alone, ghost on or off. A card at the end asks fun
  and scary (1 to 5), too short or long, and a note, and saves it to a file Claude can read.
- Each task has a status in map data: `testing` or `approved`. The PDF approves the **design**; the
  owner's rating in Practice approves the **build**.
- Real nights deal approved new tasks. Until there are enough, the old versions fill in.
- **A night cannot start alone today:** the server needs 4 players (`players.min`) unless it runs
  with HAUNTED_DEBUG=1. Practice is therefore its own kind of room: 1 player, no possessed, no win
  or loss. It does not loosen real rooms.

## 8. Order of work

Each step ends with tests passing, a commit, and a build for the owner to play.

| Step | What | Done when |
|---|---|---|
| **0** | Safe ground: branch `tasks-v2`; the frozen browser client out of the typecheck and tests; a server version check | tests pass; a copy too old for the server is told to update |
| **1** | Inventory and errand items: server, then Unity | two copies pick up, show, drop, give and lose items correctly |
| **2** | Practice room and rating card | the owner can start it alone |
| **3** | **One task to full quality: T3, the letter with the lighter** | **the owner rates it 4 or 5 before any other task is built.** Rated 4, 2026-12-01 |
| **4** | Creaks, friends' steps, the doll (small, quick wins) | the owner plays it. **Done 2026-12-01: the owner on the doll and the friend's steps: "Yes, both good"** |
| **5** | The reworks, one at a time: T10, T4, T1, T2, T5, T13, T14 | each rated. T10 rated "4 or better", 2026-12-01; T4 rated "4 or better", 2026-12-04; T1 passed ("clock is good"), 2026-12-04; T2 rated 3, 2026-12-05; fixed the same day from the owner's notes (the plug stays in the hand, yours and a friend's; slower), rechecked with the next batch. **From here in batches (section 10): T5, T13, T14 together.** Batch 1 built 2026-12-05 (the roses watered from the pump, the trunk nailed shut, the furnace fed with two scuttles and the valve turned; each alone and seen by a friend, robot runs and key frames checked, check-sim and vitest green; in `E:/HauntedLobby/try`). Owner, 2026-12-06: T13 trunk "good"; T5 could not be finished (the pour was too fiddly), so it now pours with the right mouse button; T14 now needs one scuttle or two at random. Owner, 2026-12-09: batch 1 passed ("we can pass them"), no numbers; T2's recheck taken as passed with it. **Step 5 done** |
| **6** | Rain and storm; then pictures, bed, shadow | the owner plays each; smooth on Low. **Built 2026-12-09** (section 6); awaiting the owner's rating of the four together |
| **7** | The new, one at a time: E1, E4, N7, W6, N3, W2, W5, W7 | each rated. **Batch 2 (E1, E4, N7) built 2026-12-10**: each alone, clumsy and seen by a friend, on Low too; robot runs and key frames checked; check-sim and vitest green; try files in `E:/HauntedLobby/try`. Awaiting the owner's rating of the three together |
| **8** | Full nights with bots, then friends: times, balance; old tasks removed | a whole night with only approved tasks |
| **9** | Merge to main and release together | the owner says so |

**Main stays untouched until step 9.** `render.yaml` has `autoDeploy: true`, so merging a changed
protocol would update the live server and could break the copies people already have.

**Rough size:** steps 0 to 3 are the risky part and come first. Steps 5 and 7 are the long part: 15
tasks, each its own modelling, motion, sound and tests. No date is promised.

**Two rules for every rework (owner, 2026-11-30):** stopping a task, by accident or not, keeps its progress;
and whatever a hand holds gets grips from `tools/art/blender/build_rigged_hand.py`: no finger in the thing,
the little finger against the ring finger, a straight wrist, the sleeve's end off the screen.

## 9. The owner's answers (2026-11-29)

1. **E1 and E4:** in, as solo tasks, which makes 16. E5 is out.
2. **W7:** the owner left it to Claude: the luggage room.
3. **W2 and W5:** keep, but tricky and slower, and heard only by players near that room or corridor.
4. **The bag:** big, with room to grow; salt, camera and film, fetched items and the relic all in it.

No question blocks the start. The defaults marked above are judged in Practice.

## 10. Working faster (owner, 2026-12-05)

The owner's subscription runs about a month more, and one task at a time cost too many tokens and days.
From now on:

1. **A fresh, short session per batch**, started from a one-page brief (section 10.1), not from a long history.
2. **Batches of three.** Build three tasks, then the owner plays all three in one sitting and rates them
   together. Batch 1 (T5, T13, T14) passed 2026-12-09. Rain and storm (step 6) built 2026-12-09. Batch 2 (E1, E4, N7) built
   2026-12-10. Next: W6, N3, W2, then W5, W7.
3. **A solid 4 the first time.** A 3 gets one round of fixes from the owner's notes, then work goes on. Polish only
   at the end, if time is left.
4. **Fewer pictures.** About six key frames per check (small); the robot and friend runs once a task is whole,
   not after every change.
5. **The task kit.** T1 (clock) and T2 (switchboard) are the pattern: `XLogic.cs` (Sim) with its `XCheck.cs` in
   check-sim, `X.cs` (the parts) and `XTask.cs` (hand and view), the look in `protocol.ts` and `HauntedRoom.ts`
   (clamped, reset on leaving), `Game.ShowXLook` for friends, `HandsBot` robot, `trial.test.ts`, try files. Copy
   the pattern; don't reread old tasks.
6. **If time runs short**, the new tasks get a plain version first, so a whole night is playable before the end.

### 10.1 What every brief carries

- Rules for every task: progress kept on stepping out; grips from Blender (no finger in the thing, little finger
  by the ring finger, straight wrist); nothing extra in hands; free assets; no placeholders; all numbers in
  `shared/src/config.ts`; never loosen a check to pass.
- **A held thing is drawn in the hand, not the hand at the thing:** a friend's arm turns at a capped speed
  (`BodyPose.Put`) and can trail its goal, so draw what they hold at `RemotePlayers.HeldThing`; your own thing waits
  where it is until the fingers close (see `PlugBoardTask.Show`).
- After a config change run `npx tsx tools/engine-export.ts` in the main checkout and copy `config.json` (both
  copies) into the worktree, or the build keeps the old numbers.
- Checks run in the main checkout (the worktree has no shared/node_modules): `engine/Tools/check-sim.ps1`,
  `npx vitest run`. Test windows run with `-mute`. Big output on E:.
