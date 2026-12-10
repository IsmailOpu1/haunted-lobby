// Every gameplay number lives here (PRD Section 10.7, defaults from PRD Appendix A).
// Times are seconds, distances meters, speeds meters per second unless the key says otherwise.
// Lobby settings override these at match start. No gameplay number may appear anywhere else.

export const config = {
  // The version of what the server and the game say to each other. Raise it by one whenever a
  // release changes the messages, the state or the rules, so old and new copies never share a room.
  // Copies before the check (0.9.2 and the browser) send none.
  protocol: 3,
  players: { min: 4, max: 8 },
  possessed: {
    autoByPlayers: { 4: 1, 5: 1, 6: 1, 7: 2, 8: 2 },
    maxByPlayers: { 4: 1, 5: 1, 6: 2, 7: 2, 8: 2 },
    knowEachOther: true,
  },
  match: {
    lengthMin: 15,
    lengthOptionsMin: [10, 12, 15, 20],
    introSec: 10,
    countdownSec: 5,
    quietSec: 60, // ghost asleep, no powers, no meetings
    partSplitsPct: [33.3, 66.7], // Calm | Restless | Furious after Quiet
    overtimeSec: 30,
  },
  movement: {
    walk: 2.6,
    run: 4.1,
    crouch: 1.4,
    crawl: 0.75,
    staminaSec: 5,
    staminaRegenDelaySec: 3,
    staminaRefillSec: 8,
    relicSlowPct: 15,
    hideEnterExitSec: 1,
    breathHoldSec: 6,
    breathCooldownSec: 12,
    eyeHeightM: 1.7,
    crouchEyeHeightM: 1.0,
    downedEyeHeightM: 0.4,
  },
  body: { radiusM: 0.3, heightM: 1.8 },
  interact: { rangeM: 2, reviveRangeM: 1.5, hideRangeM: 1.5 },
  health: { reviveSec: 5, bleedOutSec: 30, postReviveImmunitySec: 3 },
  // coneHalfAngleDeg: how wide the beam is, for what it lights (the client's beam and a possessed's glowing eyes).
  flashlight: { coneM: 12, coneHalfAngleDeg: 26, darkVisionM: 2, nameRevealM: 10, flickerGhostM: 15, deadGhostM: 5, deadSec: 2 },
  camera: {
    shotsPerPlayer: 1,
    shotOptions: [0, 1, 2, 3],
    curseGlowSec: 10,
    captureRangeM: 10,
    flashVisibleM: 15,
    flashGhostHearM: 10,
    photoFovDeg: 60, // what counts as "in the frame"
  },
  salt: {
    perPlayer: 2,
    options: [1, 2, 3, 4],
    carryMax: 4,
    placeSec: 1,
    lineWidthM: 2,
    ghostFreezeSec: 3,
    jarsPerPlayerSlot: 1,
    // Chosen in Phase 4: where the line lands and how close the ghost must come to trigger it.
    placeAheadM: 1.0,
    triggerRadiusM: 0.35,
    jarRangeM: 1.5,
    // How high a jar stands (on a sideboard): where a hand is seen to take it.
    jarHeightM: 0.79,
  },
  // The bag (GDD 26.18). reserved slots are for salt, the camera and the relic; the rest hold items.
  bag: {
    slots: 15,
    row: 5,
    reserved: 3,
    pickUpM: 1.5,
    // An item this close is at your feet: it is picked up whichever way you look.
    feetM: 0.6,
    pickUpHalfAngleDeg: 60,
    giveM: 2,
    seeM: 15,
    dropGhostHearM: 4,
    // A dropped thing nobody picks up goes back where it first lay after this long.
    returnSec: 90,
  },
  // Things fetched for tasks (GDD 26.18): an item is data, so a new one needs no new rules.
  items: {
    lighter: { name: "Brass lighter" },
    windingKey: { name: "Winding key" },
    operatorNotes: { name: "Operator's notes" },
    // The batch of chores after the switchboard (GDD 26.18). Too big for the bag (hand): it hangs from your left hand
    // by its bail while you own it, and you take nothing else big until it is put down. A heavy one also slows you as
    // a relic does (relicSlowPct).
    bucket: { name: "Zinc bucket", hand: true },
    hammerNails: { name: "Hammer and nails" },
    coalScuttle: { name: "Coal scuttle", hand: true, heavy: true },
    // Restore the power (E1): a porcelain fuse, set down in the panel's tray the first time the panel is opened.
    fuse: { name: "Fuse" },
  },
  tasks: {
    perPlayer: 3,
    options: [2, 3, 4, 5],
    minSec: 10,
    maxSec: 20,
    noisyFailGhostHearM: 10,
    // Chosen in Phase 4: how close you must stand, and the shortest time the server accepts
    // for a finished minigame (a little under minSec so fast players are not refused).
    useRangeM: 1.5,
    serverMinSec: 7,
    // How often one player's noisy fails can reach the ghost.
    noiseCooldownSec: 1,
    // Hands-on tasks in the 3D world (GDD 26.5), each aimed at 10 to 20 s. Mouse movement is
    // in screen pixels; "Px" numbers are how far you move the mouse while holding the button.
    hands: {
      // A match in your hand (candelabra, letter): flick down while holding the button to strike
      // it (a weaker flick only sparks). It burns burnSec; turning the view faster than
      // outRadPerSec blows it out, and a new one takes newMatchSec to reach for.
      match: { burnSec: 8, strikePxPerSec: 1500, sparkPxPerSec: 600, newMatchSec: 1, outRadPerSec: 3.5 },
      // Hold the flame on each wick (within aimM of its tip) until it catches; it cools off the flame.
      candelabra: { wicks: 5, lightSec: 1.5, coolPerSec: 1, aimM: 0.045 },
      // The letter hangs from the mantel and sways in the draught (swayM each way). Keep the flame
      // within aimM under it until it has had catchSec of heat; it cools off the flame. Then it
      // burns for burnSec and drops into the grate. A held-still flame catches it slowly; following
      // the sway catches it fast.
      letter: { catchSec: 6, coolPerSec: 0.6, burnSec: 1.5, swayM: 0.12, swayPeriodSec: 3.4, aimM: 0.09 },
      // The new letter, being tried (GDD 26.18): the same swaying letter and heat, but with the lighter
      // you fetched. A flick of strikePxPerSec lights it (a weaker one sparks) and it never burns out;
      // turning faster than outRadPerSec blows it out, and relightSec must pass before the next strike.
      lighter: { settleSec: 0.4, strikePxPerSec: 1000, sparkPxPerSec: 400, relightSec: 0.5, outRadPerSec: 3.5, catchSec: 6, coolPerSec: 1.2, burnSec: 4.5, leftBurntShare: 0.7, leftHeatShare: 0.75, lookHz: 10, strikesMax: 999, swayM: 0.12, swayPeriodSec: 3.4, aimM: 0.07 },
      // A puzzle (GDD 26.5): set the stopped clock to the time in the guest book. Grab the face and
      // drag to turn the minute hand (degPerPx, at most maxDegPerSec); it ticks every tickMin. Let go
      // within toleranceMin of the time and after settleSec it starts.
      clock: { degPerPx: 0.6, maxDegPerSec: 300, toleranceMin: 2, settleSec: 0.6, tickMin: 5 },
      // The new clock, being tried (GDD 26.18): the same puzzle, but run down: wound first with the key you fetched,
      // then set with a fingertip on the minute hand (the clock's numbers above). The key winds one way only, `turns`
      // times round, keyDegPerPx a pixel of the mouse, at most maxKeyDegPerSec. The fingers twist it twistDeg at most
      // (half a turn: its two-lobed handle is pinched again the same way only half a turn on), then take regripSec to
      // let go and take it again. The door takes doorSec to open (the hand's reach included) and shutSec to be shut
      // (the hand comes back to it first), the key fitSec to go in or out and bagSec to come from the bag or go back to
      // it. The key goes in the hole at three o'clock: a stopped hand within keyClearDeg of it would be in the key's
      // way, so the clock stops stopShiftMin later until none is.
      // Hold the trunk shut (T13, being tried, GDD 26.18): the hand takes the nails from the bag (bagSec) and sets one in
      // each of `nails` marks (setSec each), then takes the hammer (bagSec). Held, the button leans you on the lid
      // (pressSec; let go, liftSec); it is shut flush at pressedMin. Moving the mouse up raises the hammer (raisePerPx, at
      // most raisePerSec; it sinks in lowerSec when the button is up); from raiseMin a move down faster than flickPxPerSec
      // swings it, landing after blowSec. `blows` blows drive a nail home. Something inside heaves every heaveMinSec to
      // heaveMaxSec (a scratch warnSec before it; the heave lasts heaveSec, lifting the lid heaveM). A blow landing in a
      // heave bends the nail: the claw pulls it (pullSec) and a new one is set. Not leant on, the lid bursts up burstM for
      // burstSec and knocks the nail under way back a blow. Unleant, it stands ajarM open. The last thump lasts quietSec.
      nailTrunk: { nails: 3, bagSec: 0.9, setSec: 1.1, pressSec: 0.35, liftSec: 0.3, pressedMin: 0.9, raisePerPx: 0.012, raisePerSec: 2.6, lowerSec: 0.6, raiseMin: 0.6, flickPxPerSec: 450, blowSec: 0.24, blows: 3, heaveMinSec: 2.4, heaveMaxSec: 4.6, warnSec: 0.9, heaveSec: 0.5, heaveM: 0.025, ajarM: 0.018, burstM: 0.09, burstSec: 0.7, pullSec: 1.5, quietSec: 1.8, lookHz: 10 },
      // Water the dead roses (T5, being tried): the left hand swings the bucket up from your side (sideSec; it is too big
      // for the bag) and sets it under the pump's spout (placeSec). Hold the button on the lever and move the mouse down and up to pump (leverPerPx, at most
      // leverMaxPerSec); the first primeStrokes strokes only cough, then each stroke down gives perStroke of a bucket.
      // Strokes quicker than minStrokeSec lose the prime; standing loseSec loses it too. Full (fullAt), the hand lifts it
      // (liftSec) and carries it over the pots: hold a button and move the mouse along (uPerPx, at most uMaxPerSec). Hold
      // the right button and it tips (at most tiltMaxPerSec) just past what its water needs, to pour pourPerSec (the owner,
      // 2026-12-06: the right button pours); let go and it rights itself in rightSec. Tipped further it would pour up to
      // flowPerSec. Water within potR of a pot soaks in at soakPerSec; a soaked pot drinks no more, so water poured on it
      // stands, and past poolMax it runs over the rim and is lost. Each pot takes soakNeed. Empty with pots still dry, the
      // bucket goes back under the spout. At the end it comes back down to your side (sideSec).
      waterRoses: { pots: 3, sideSec: 0.9, placeSec: 1.3, leverPerPx: 0.006, leverMaxPerSec: 3, primeStrokes: 2, perStroke: 0.15, minStrokeSec: 0.85, loseSec: 25, fullAt: 0.97, liftSec: 1.1, uPerPx: 0.0012, uMaxPerSec: 0.3, tiltMaxPerSec: 0.6, rightSec: 0.7, pourPerSec: 0.07, flowPerSec: 0.22, potR: 0.075, soakPerSec: 0.075, poolMax: 0.09, soakNeed: 0.22, lookHz: 10 },
      // Feed the furnace, then the valve (T14, being tried): two coal scuttles fetched (each heavy) stand by the furnace
      // once brought. Hold the button on the firebox door's bar and move the mouse right to open it, its hinge on the right
      // (doorPerPx, at most doorMaxPerSec; left shuts it); pulled past doorFreeAt it swings on open by
      // its own weight (doorSwingPerSec). The fire was banked overnight (startFire): opened
      // on it the first time, it may blow back (blowbackChance). The hand takes a scuttle
      // (takeSec) to the mouth: move the mouse up to tip it (tiltPerPx, at most tiltMaxPerSec; righted in rightSec). Past
      // tiltStart coal pours, up to coalPerSec of a scuttle; faster than chokeAt for chokeSec chokes the fire (smoke,
      // fire down by chokeLoss). Each scuttle burnt is half the fire, which grows in fireSec. Emptied, it is set down
      // (setSec). Both fed and the door shut, turn the valve wheel (wheelDegPerPx, at most wheelMaxDegPerSec; the hand
      // takes it again every regripDeg in regripSec): the pressure settles, in about pressureSec, at the fire's height
      // less ventShare of it times the valve's opening (openDeg is fully open), from startPressure, followed by the needle
      // in needleSec. Held between safeMin and safeMax for holdSec, it is done; past dangerAt the boiler bangs.
      furnace: { scuttles: 2, doorPerPx: 0.005, doorMaxPerSec: 0.8, doorFreeAt: 0.6, doorSwingPerSec: 0.45, blowbackChance: 0.4, takeSec: 1.6, tiltPerPx: 0.005, tiltMaxPerSec: 0.8, rightSec: 0.6, tiltStart: 0.35, coalPerSec: 0.28, chokeAt: 0.24, chokeSec: 0.5, chokeLoss: 0.15, fireSec: 4, setSec: 1.1, wheelDegPerPx: 0.4, wheelMaxDegPerSec: 110, regripDeg: 80, regripSec: 0.45, openDeg: 720, ventShare: 0.9, pressureSec: 3, startPressure: 0.12, startFire: 0.25, needleSec: 0.6, safeMin: 0.52, safeMax: 0.7, holdSec: 4, dangerAt: 0.92, lookHz: 10 },
      // Restore the power (E1, being tried, GDD 26.18): the lighting panel on the Service Room's east wall, a second panel
      // well away from the Blackout's fuse box. `fuses` porcelain fuses stand in a row; one of them is burnt out (from the night's
      // seed). The fuse you fetched is laid in the panel's tray (stowSec) the first time. The main switch's lever is up
      // (live): hold it and move the mouse down to pull it (leverPerPx, at most leverMaxPerSec); let go and it springs to
      // the nearer end in snapSec. Hold a fuse and move the mouse down to draw it out (pullPerPx, at most pullMaxPerSec);
      // let go and it slides home again. Drawn past arcAt with the lever up, it arcs: a flash and a crack the ghost hears,
      // the hand starts back for arcSec, and the fuse is home again. Out, the hand turns it in the light (inspectSec): a
      // burnt one goes to the bag (bagSec), a whole one back in its clips (backSec). Click the empty clips and the hand
      // takes the new fuse from the tray (takeSec); move the mouse up to push it home (pushPerPx, at most pushMaxPerSec),
      // past arcAt with the lever up it arcs too. Its clips full and the lever up, the lights come up in onSec.
      fusePanel: { fuses: 4, stowSec: 1.2, leverPerPx: 0.005, leverMaxPerSec: 2.2, snapSec: 0.18, pullPerPx: 0.0045, pullMaxPerSec: 1.1, arcAt: 0.45, arcSec: 0.7, inspectSec: 1.5, bagSec: 1.0, backSec: 1.0, takeSec: 1.1, pushPerPx: 0.0045, pushMaxPerSec: 1.0, onSec: 2.0, lookHz: 10 },
      // Open the safe (E4, being tried, GDD 26.18): a small iron safe on the floor of Guest Room 1. Its dial has `numbers` numbers; the
      // code is `wheels` of them (from the night's seed, at least apart from each other), each written on a card in a
      // different upstairs room, with which of them it is. Hold the dial and move the mouse right to turn it right
      // (degPerPx, at most maxDegPerSec). Every number passes with a tick; at the wheel's number, and at `decoys` others
      // (at least apart from it), the fence touches a gate: a double click and the dial gives a little. The first number
      // is set turning right, the second left, the third right: turn back more than reverseDeg past a number and the
      // turn ends there; ended within gateDeg of the wheel's number, the wheel is caught (a clunk), anywhere else the
      // wheels fall loose (a rattle) and it starts again from the first. On the third, hold the handle and move the mouse
      // down to turn it (handlePerPx, at most handleMaxPerSec): on the code the bolts draw; else it jams at jamAt (a clank
      // the ghost hears) and the wheels fall loose. Then pull the door (doorPerPx): past doorFreeAt it swings open by its
      // own weight (doorSwingPerSec), and the task is done once it is open.
      safe: { numbers: 40, wheels: 3, decoys: 2, apart: 5, degPerPx: 0.22, maxDegPerSec: 160, reverseDeg: 5, gateDeg: 4, handlePerPx: 0.006, handleMaxPerSec: 1.6, jamAt: 0.18, jamSec: 0.6, doorPerPx: 0.004, doorMaxPerSec: 0.8, doorFreeAt: 0.3, doorSwingPerSec: 0.7, lookHz: 10 },
      // The guest who isn't there (N7, being tried, GDD 26.18): in Guest Room 3, your camera from the bag (raiseSec to the
      // eye, lowerSec back; the task's plates are its own, so it spends none of your shots). Only through the lens a guest
      // stands at one of the room's spots, a different one for each of `shots` photographs. Framed within frameDeg of the
      // middle, no farther than nearM, and turned slower than steadyRadPerSec, the lens focuses on it in focusSec (it
      // drifts out in unfocusSec otherwise). A click takes a photograph (flashSec of light): focused, it is taken and the
      // guest is gone, to stand somewhere else after goneSec; not, it is wasted, and the flash is a noise the ghost hears.
      // Before the last it stands behind you, lastM away; framed, it may come at you (lungeChance) over lungeSec.
      guest: { shots: 3, raiseSec: 1.1, lowerSec: 0.9, frameDeg: 7, nearM: 5.5, steadyRadPerSec: 0.45, focusSec: 0.9, unfocusSec: 0.5, flashSec: 0.3, goneSec: 1.6, lastM: 1.4, lungeChance: 0.5, lungeSec: 0.7, lookHz: 10 },
      windClock: { turns: 1.5, keyDegPerPx: 0.5, maxKeyDegPerSec: 240, twistDeg: 180, regripSec: 0.45, doorSec: 1.4, shutSec: 1.8, fitSec: 0.5, bagSec: 0.6, keyClearDeg: 14, stopShiftMin: 30, lookHz: 10 },
      // Turn the heavy valve wheel (at most maxDegPerSec) to bring the gauge's needle into the safe
      // band and keep it there holdSec. Each wheel position gives a steady pressure (fully open lowers
      // it by dropFullOpen); the needle follows with a lag and draughts wobble it.
      boiler: { degPerPx: 0.3, maxDegPerSec: 60, maxOpenDeg: 360, startPressure: 0.95, dropFullOpen: 0.8, followPerSec: 1.2, wobble: 0.04, safeMin: 0.45, safeMax: 0.6, holdSec: 5 },
      // Grab a crooked portrait and drag sideways to level it (heavy: at most maxDegPerSec). Let go
      // within levelDeg and it settles after holdSec. One is haunted and swings crooked once more.
      portraits: { count: 3, minTiltDeg: 20, maxTiltDeg: 35, degPerPx: 0.15, maxDegPerSec: 18, levelDeg: 2, holdSec: 1, hauntedReturnDeg: 25 },
      // A puzzle (GDD 26.5): two jugs, a pump and a bucket. Get exactly target into the vase (it
      // holds vaseCap). One puzzle is picked at random; each fill, pour or tip takes pourSec.
      roses: {
        puzzles: [
          { jugs: [3, 5], target: 4 },
          { jugs: [5, 7], target: 3 },
          { jugs: [4, 9], target: 6 },
        ],
        vaseCap: 12,
        pourSec: 1.2,
      },
      // Grab a plug from its hook and drag it (mPerPx, at most maxMPerSec) onto the socket with the
      // same colour; hold it there seatSec while it seats. The wrong socket sparks and throws it back.
      switchboard: { cables: 4, mPerPx: 0.0012, maxMPerSec: 0.6, snapM: 0.05, seatSec: 1.5 },
      // The new switchboard, being tried (GDD 26.18): `cables` plugs stand in the desk; the board has `jacks` numbered
      // jacks, and the operator's notes say which number each cable goes to. The notes take bagSec from the bag and
      // clipSec to clip on (and bagSec back at the end). A plug comes up out of the desk in liftSec and moves on the
      // board's face (mPerPx, at most maxMPerSec, no higher than topV above the board's middle and halfU to either side);
      // within snapM of a jack it stops there, and held there seatSec it is home. A move of over pullAwayM takes it off
      // again. A wrong jack sparks; a plug let go or thrown back falls into the desk in dropSec. With all home the calls go
      // through for callSec, then the hand pulls each cord out in pullSec.
      plugBoard: { cables: 4, jacks: 8, bagSec: 0.6, clipSec: 0.8, liftSec: 0.7, mPerPx: 0.001, maxMPerSec: 0.4, topV: 0.3, halfU: 0.36, snapM: 0.03, seatSec: 1.1, pullAwayM: 0.04, dropSec: 0.6, callSec: 1.6, pullSec: 0.6, lookHz: 10 },
      // A cloth in your hand: hold the button on the mirror and move the mouse to wipe (a brushM
      // wide patch). Faster than maxMPerSec (judged over paceSec) only smears. Done at clearPct.
      // Sometimes a face shows in the glass for faceSec once it is faceAtPct clear (a scare only).
      mirror: { cols: 12, rows: 16, widthM: 0.6, heightM: 0.9, brushM: 0.08, mPerPx: 0.0012, maxMPerSec: 0.35, paceSec: 0.15, clearPct: 90, faceChance: 0.5, faceAtPct: 55, faceSec: 0.9 },
      // The new mirror, being tried (GDD 26.18): your bare palm on the glass. Hold the button and move the
      // mouse; the hand follows (followPerSec) at most maxHandMPerSec, its middle within reachXM and reachYM
      // of the glass's. It clears what is under it (an oval, brushXM by brushYM from its middle), clearPerM
      // of the fog for each metre it moves; faster than maxMPerSec (judged over paceSec) only smears. Done
      // at clearPct. Friends are sent the fog as cols by rows, lookHz times a second. Once it is
      // scareAtPct clear your reflection may go wrong (scareChance): it stops copying you for stillSec,
      // lays its palm on the glass over palmSec and lunges for lungeSec.
      wipe: { cols: 12, rows: 16, fineCols: 96, fineRows: 144, widthM: 0.6, heightM: 0.9, reachXM: 0.2, reachYM: 0.3, brushXM: 0.12, brushYM: 0.15, mPerPx: 0.0011, followPerSec: 12, maxHandMPerSec: 1.2, maxMPerSec: 0.55, paceSec: 0.15, clearPerM: 16, smearPerM: 1.2, clearPct: 86, settleSec: 0.4, lookHz: 10, startsMax: 999, scareAtPct: 55, scareChance: 0.6, stillSec: 1.3, palmSec: 0.9, lungeSec: 0.45 },
      // Press the sprung lid down (pressPx of dragging) and hold it shut pressSec until it clicks. Then
      // turn each latch a quarter (degPerPx, at most maxDegPerSec), each within popSec of the last,
      // or the lid bursts open again.
      trunk: { pressPx: 160, springPerSec: 2, pressSec: 2, latches: 3, degPerPx: 0.5, maxDegPerSec: 45, popSec: 5 },
      // A puzzle (GDD 26.5): the piano plays a tune (a note every notePlaySec, its key down for
      // noteShowSec) after listenPauseSec; play it back. Each of the rounds adds a note to the
      // firstNotes. A key rings ringSec. A wrong key is a sour, noisy note, and after wrongPauseSec
      // the tune plays again. The new piano, being tried (GDD 26.18), tells friends how it looks lookHz times
      // a second (its counts stop at countMax), and each note it plays at once.
      piano: { keys: 8, rounds: 3, firstNotes: 4, notePlaySec: 0.55, noteShowSec: 0.35, ringSec: 0.3, listenPauseSec: 0.8, wrongPauseSec: 1.2, lookHz: 10, countMax: 9999 },
      // Fold the sheet in half three times: grab it and pull (pxPerFold of dragging, at most
      // maxPerSec of a fold a second). Let go short of snapAt and it slides back (dropPerSec).
      sheets: { folds: 3, pxPerFold: 500, maxPerSec: 0.35, snapAt: 0.97, dropPerSec: 3 },
      // Rock the cradle by pushing it with the mouse (pushRadPerPx). It swings on its own with
      // periodSec and slows by dampPerSec. While the swing stays between minAmpRad and maxAmpRad the
      // baby calms; fillSec of that and it sleeps. Past cryAmpRad, or a push faster than
      // cryPxPerSec, the baby cries (a noise), losing cryLoseSec and calming for none of cryPauseSec.
      cradle: { periodSec: 2.2, pushRadPerPx: 0.002, dampPerSec: 0.25, minAmpRad: 0.12, maxAmpRad: 0.3, cryAmpRad: 0.42, cryPxPerSec: 1500, fillSec: 11, cryLoseSec: 2, cryPauseSec: 1.5 },
      // Drag each shutter shut (open 1 to shut 0) and hold it until the latch clicks. The wind
      // pulls on it, and gusts you can hear coming pull harder. Let go nearly shut and it slams.
      shutters: { count: 3, pxToClose: 420, windPerSec: 0.08, gustEverySec: [2.5, 4.5], warnSec: 0.9, gustSec: 1.1, gustPerSec: 0.9, heldGustFactor: 0.6, latchAt: 0.05, latchSec: 2.2, slamBelow: 0.4 },
      // Turn each knob to its narrow "off" notch at 0 degrees. Turned slower than catchDegPerSec
      // it clicks into the notch and the flame dies over settleSec; faster, it slips past.
      stove: { knobs: 3, degPerPx: 0.25, startMinDeg: 90, startMaxDeg: 240, notchDeg: 8, catchDegPerSec: 120, detentDeg: 10, settleSec: 2 },
    },
  },
  relics: {
    count: 3,
    options: [2, 3, 4, 5],
    minSpacingM: 20,
    whisperM: 8,
    extractMinSec: 10,
    extractMaxSec: 15,
    placeSec: 3,
    carryHearingBonusPct: 25,
    dropGhostHearM: 8,
    // Chosen in Phase 4: reach for searching a spot or picking a relic up, the shortest time
    // the server accepts for a taking minigame, how far away a dropped relic can be seen,
    // and how often each player hears where nearby relics are.
    useRangeM: 1.5,
    serverMinSec: 6,
    seeDroppedM: 15,
    nearUpdateHz: 5,
    // Searching a group of places (GDD 26.5): an empty place takes a short search and makes a
    // small noise; the server refuses a search shorter than serverMinSec. The whisper is
    // "close" within closeM and "very close" within veryCloseM; its arrow shows only beyond closeM.
    search: { serverMinSec: 2, noiseM: 5, closeM: 3, veryCloseM: 1 },
    hands: {
      // Scoop by moving the mouse down while holding the button. Searching a place takes
      // searchPx of scooping; taking the relic out takes takePx more. Faster than maxPxPerSec
      // only counts fastFactor of the extra and throws soil (a noise).
      dig: { searchPx: 1800, takePx: 4200, maxPxPerSec: 700, fastFactor: 0.3 },
      // A dial lock: turn the dial (degPerPx) right to the first pin, left to the next, and so on.
      // The dial is stiff: it turns at most maxDegPerSec however fast you drag, and every pin clicks
      // as it passes. Each pin is minGapDeg to maxGapDeg on from the last. The dial ticks every tickDeg.
      lockbox: { pins: 4, degPerPx: 0.4, maxDegPerSec: 80, minGapDeg: 140, maxGapDeg: 220, tickDeg: 15 },
      // Reach into the dark water: the hand moves mPerPx (at most maxMPerSec) in a sizeM square. Within
      // feelM of the relic, hold still (under stillMPerSec) for grabSec to grip it, then pull up
      // pullPx (at most pullPxPerSec). Let go while pulling and it slips back.
      drain: { sizeM: 0.5, relicMinM: 0.18, mPerPx: 0.0008, maxMPerSec: 0.12, feelM: 0.07, stillMPerSec: 0.03, grabSec: 2.5, pullPx: 500, pullPxPerSec: 200 },
    },
  },
  // Who was the ghost? (GDD 26.13): the offering on the altar before the ritual.
  mystery: {
    offerHoldSec: 3,
    // A wrong offering: the relic crumbles, the ghost hunts at once, and the altar waits this long.
    wrongWaitSec: 30,
    // The relics stand in a row on the altar, this far apart.
    standSpacingM: 0.6,
  },
  ritual: {
    baseSec: 45,
    options: [30, 45, 60],
    circleRadiusM: 4,
    circleMinByPlayers: { 4: 2, 5: 2, 6: 2, 7: 3, 8: 3 },
    extraPlayerSpeedPct: 25,
    maxSpeedBonusPct: 50,
    drainPctPerSec: 1,
  },
  taint: {
    minProgressPct: 20,
    windowSec: 5,
    cleanseSec: 2,
    cleanseSaltCost: 1,
    progressMultiplier: 0.5,
    maxPerMatch: 2,
    cooldownSec: 45,
  },
  ghost: {
    hearingM: { run: 16, walk: 8, crouch: 3, door: 12, hiddenBreath: 2 },
    sightM: { flashlightOn: 20, flashlightOff: 8 },
    preHuntSilenceSec: 2,
    hidingChecks: 2,
    hidingCheckSec: 3,
    parts: {
      calm: { wander: 1.4, hunt: 2.4, betweenHuntsSec: 75, huntSec: 20 },
      restless: { wander: 1.75, hunt: 2.75, betweenHuntsSec: 50, huntSec: 25 },
      furious: { wander: 2.25, hunt: 3.1, betweenHuntsSec: 30, huntSec: 30 },
    },
    difficulty: {
      easy: { intervalMult: 1.25, speedMult: 0.9 },
      normal: { intervalMult: 1.0, speedMult: 1.0 },
      hard: { intervalMult: 0.8, speedMult: 1.05 },
    },
    playerCountIntervalMult: { 4: 1.1, 5: 1.0, 6: 1.0, 7: 0.9, 8: 0.9 },
    ritualBetweenHuntsSec: 15,
    postMeetingGraceSec: 15,
    blackoutSpeedMult: 1.1,
    // Body and behaviour details not set in the GDD (chosen in Phase 2, tune in playtests).
    radiusM: 0.3,
    heightM: 2.1,
    catchRangeM: 0.8,
    // A player squeezed somewhere too narrow for the ghost to walk: it comes as close as it can,
    // up to this far short, instead of standing still (found in Phase 8, when inner walls moved
    // where test players wandered).
    closeInM: 2,
    // Shut in by furniture, it glides out to open floor at most this far away (found 2026-11-29).
    wayOutM: 5,
    sightFovDeg: 140,
    investigateLookSec: 3,
    // After investigating a spot, clues near it are ignored for a while so the ghost moves on.
    investigateCooldownSec: 8,
    investigateIgnoreRadiusM: 4,
    retreatSec: 8,
    reappearMinDistM: 12,
    repathSec: 0.25,
    stuckSec: 4,
    hidingCheckRadiusM: 6,
    doorOpenRangeM: 1.0,
    // Clients receive the ghost's position only within this range (anti wall-hack, PRD 10.3).
    interestRangeM: 25,
  },
  voice: {
    whisperBelowNormalDb: 10,
    shoutAboveNormalDb: 8,
    playerHearM: { whisper: 3, normal: 15, shout: 25 },
    ghostHearM: { whisper: 0, normal: 6, shout: 20 },
    fullVolumeWithinM: 3,
    wallVolumeMult: 0.5,
    subscriptionRefreshMs: 250,
    micRequired: true,
    openMicOnly: true,
    micLostAfterSec: 10,
    micLostCountsAs: "normal",
    // Loudness measurement (server side, from the real audio). dBFS: 0 is the loudest possible.
    silenceDbfs: -50, // quieter than this counts as not talking
    micCheckSec: 4, // how long the mic check listens to "your normal"
    micCheckMinVoicedSec: 1, // how much of that must be actual talking
    defaultNormalDbfs: -30, // used until a player has done the mic check
    // Voices are delivered (routed) within the loudest range; the volume curve does the rest.
    routeRangeM: 25,
    // How long your talking level is kept after you go quiet, so pauses between words do not
    // cut the start of the next word. The ghost still uses your loudness right now.
    levelHoldSec: 1.5,
    // Quiet mics are boosted toward this level when played to others (whispers stay quieter).
    playbackTargetDbfs: -20,
    maxPlaybackBoost: 4,
  },
  powers: {
    slamDoor: { unlockSec: 60, cooldownSec: 30, rangeM: 6, lockSec: 15, breakPushers: 2, breakSec: 2, ghostHearM: 12, sameVictimSec: 60 },
    summon: { unlockSec: 120, cooldownSec: 60, targetRangeM: 15, spawnMinM: 6, spawnMaxM: 10, whisperM: 5, eyeGlowSec: 1, protectAfterHitSec: 30 },
    blackout: { unlockAtPart: "restless", usesPerMatch: 1, fuseFixSec: 5, autoRestoreSec: 60 },
    // Alter a clue (GDD 26.13): a showing clue within rangeM changes to point at someone else.
    alterClue: { unlockSec: 60, usesPerMatch: 1, rangeM: 3 },
    cooldownSpeed: { slow: 1.25, normal: 1.0, fast: 0.75 },
    // How often a possessed player is told their cooldowns and curse glow.
    statusEverySec: 0.5,
  },
  meetings: {
    bellUsesPerPlayer: 1,
    bellOptions: [0, 1, 2, 3],
    bellHoldSec: 2,
    reportRangeM: 3,
    // How long to hold E on a body to report it, and how long the vote's result stays up (GDD 26.12).
    reportHoldSec: 1,
    resultSec: 6,
    minGapSec: 30,
    evidenceSec: 30,
    evidenceOptions: [15, 30, 45, 60],
    discussionSec: 60,
    discussionOptions: [30, 60, 90, 120],
    voteSec: 20,
    voteOptions: [15, 20, 30],
    revealRole: true,
    anonymousVoting: false,
  },
  wisps: { speed: 4, canDoTasks: true, ouija: true },
  identity: { nameLitRangeM: 10, nameAlwaysWithinM: 2 },
  disconnect: { holdSec: 60 },
  // The match log (PRD 10.6): a power counts as "near" when a living investigator is this close.
  matchLog: { nearInvestigatorM: 15 },
  // The old house's own sounds (GDD 23, tasks-v2 section 6). A board cracks under your own step now
  // and then, never while you stand still; far steps that are nobody's come only while you walk. A
  // friend's step is made `gain` times louder than your own, and falls off with distance from refM.
  house: {
    creaks: { walk: 0.09, run: 0.14, crouch: 0.04, minGapSec: 6, nearM: 0.3, farM: 1.6, minGain: 0.16, maxGain: 0.42, minRate: 0.85, maxRate: 1.12 },
    farSteps: { minGapSec: 50, maxGapSec: 110, afterStepSec: 1, minM: 10, maxM: 16 },
    friendSteps: { gain: 3.6, crouchGain: 2.2, refM: 2, rolloff: 0.9 },
  },
  // The rain and the storm (tasks-v2 section 6, row 1). Lightning strikes come at random gaps that
  // every player shares: they are worked out from the night clock and the room's code, so the server
  // decides them without a message. A strike is nearKm to farKm away; its thunder comes after the
  // flash by the distance over soundMps, louder and sharper the nearer. A flash lasts flashSec, a few
  // flickers; Photosensitive mode keeps it to photoPeak of its light, rising over photoRiseSec, one
  // soft swell. The rain's loudness before the player's own rain slider: out in the courtyard; deep
  // indoors, muffled under inCutHz (the old drone gave headaches, GDD 26.5: it stays far under your
  // steps); and at an opening to the courtyard (a door or a window) within openingM, muffled under
  // openingCutHz. Thunder indoors is thunderInShare of its loudness outside.
  storm: {
    firstSec: 20,
    minGapSec: 45,
    maxGapSec: 110,
    nearKm: 0.7,
    farKm: 5,
    soundMps: 343,
    flashSec: 0.55,
    photoPeak: 0.3,
    photoRiseSec: 0.4,
    rainOutGain: 0.26,
    rainInGain: 0.028,
    rainOpeningGain: 0.1,
    openingM: 7,
    inCutHz: 550,
    openingCutHz: 2400,
    thunderGain: 0.6,
    thunderInShare: 0.45,
  },
  // Small frights only one player sees, and the server is not told (tasks-v2 section 6). None in a
  // hunt, the silence before one or a meeting. At least minGapSec apart; "Fewer" in the options
  // stretches every gap. The Nursery's doll turns to you only while you do not see it.
  scares: {
    minGapSec: 25,
    fewerFactor: 3,
    doll: { seenM: 14, turnAfterSec: 1.5, headTurnDeg: 165, headUpDeg: 28, rockNearM: 8, rockMinGapSec: 35, rockMaxGapSec: 90, rockSec: 9, rockRad: 0.13, rockPeriodSec: 1.7 },
    // S1, the bed that breathes: walking into a guest bed's room (within roomM, the bed not in view)
    // gives it this chance of a shape under the sheet. Within nearM it breathes (one breath each
    // breathSec). Look away for awaySec and back: it has sat up (sitChance) or is gone. Sitting, it
    // goes the next time you look away, or after sitSeenSec in view. Once a night per bed.
    bed: { roomM: 6, chance: 0.3, nearM: 2, breathSec: 4.6, awaySec: 0.7, sitChance: 0.5, sitSeenSec: 4 },
    // Pictures that watch: coming within nearM of a portrait not in view gives it this chance. While
    // seen its eyes follow you; look away for awaySec and its head has turned to you; look away again
    // and it is as it was. Rarely (lungeChance) the face lunges at you instead, once you are within
    // lungeM and looking at it: for lungeSec, and the canvas stays empty until you look away. Once a
    // night per picture.
    pictures: { nearM: 7, chance: 0.3, awaySec: 0.7, lungeChance: 0.2, lungeM: 3.2, lungeSec: 0.45 },
    // A shadow that watches: every checkSec a chance of a still dark figure at a doorway minM to maxM
    // away on your floor, in plain line of sight but not in view. It goes when your torch is on it,
    // when you come within goneM, when you look away once you have seen it, or after seenSec in view
    // (it melts into the dark); never seen for unseenSec, it goes too.
    shadow: { checkSec: 30, chance: 0.25, minM: 9, maxM: 16, goneM: 7, seenSec: 5, unseenSec: 45 },
  },
  // Possessed draw weight is 1 / (1 + timesPossessedThisSession) (GDD Section 19).
  rotation: { baseWeight: 1 },
  net: {
    tickRate: 20,
    slowStateRate: 5,
    interpolationMs: 100,
    // Anti speed-hack: a player may run at most this far ahead of server time.
    maxInputAheadSec: 0.25,
    maxQueuedInputs: 30,
  },
  room: { codeLength: 5, codeAlphabet: "ABCDEFGHJKLMNPQRSTUVWXYZ", nameMaxLength: 16 },
  // Lobby settings (GDD 20). Each preset lists only what it changes from Standard; codes go in
  // the settings code (GDD 5), e.g. STD-15-P1. Beginner is 20 min (GDD 26.14).
  settings: {
    possessedOptions: ["auto", 1, 2],
    difficultyOptions: ["easy", "normal", "hard"],
    circleOptions: ["auto", 2, 3],
    cooldownSpeedOptions: ["slow", "normal", "fast"],
    presets: {
      standard: { code: "STD", changes: {} },
      beginner: { code: "BEG", changes: { lengthMin: 20, difficulty: "easy", tasksPerPlayer: 2, cameraShots: 2, saltPerPlayer: 3, discussionSec: 90 } },
      hardcore: { code: "HRD", changes: { lengthMin: 10, difficulty: "hard", tasksPerPlayer: 4, saltPerPlayer: 1, revealRole: false, anonymousVoting: true } },
    },
    customCode: "CUS",
  },
} as const;

export type Config = typeof config;
