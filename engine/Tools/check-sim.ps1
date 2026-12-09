# Builds the checks in engine/Tools with Windows' own C# compiler (no Unity or .NET SDK needed) and
# runs them against engine-data/ (made by tools/engine-export.ts):
#   MovementCheck: Movement.cs against the TypeScript movement's 780 steps.
#   WorldCheck: World.cs (floors, stairs) against levels.ts, and the client's collision against Rapier.
#   HandsCheck: the hands-on task rules (HandsLogic*.cs), as client/src/hands/logic.test.ts checks them.
#   KeysCheck: the key bindings (Keys.cs), as client/src/keys.test.ts checks keys.ts.
#   BagCheck: the bag's slots (Bag.cs).
#   LighterCheck: burning the letter with the lighter (LighterLogic.cs).
#   WipeCheck: wiping the mirror with your palm (WipeLogic.cs).
#   PianoCheck: the new piano: rounds kept, wrong keys (PianoLogic, HandsLogic3.cs).
#   ClockCheck: the new clock: the door, the key, the winding and the hands (WindClockLogic.cs).
#   PlugCheck: the new switchboard: the notes' lines, plugging home, sparks, progress kept (PlugBoardLogic.cs).
#   NailCheck, RosesCheck, FurnaceCheck: the trunk, the roses and the furnace (NailTrunkLogic, WaterRosesLogic, FurnaceLogic).
#   ScaresCheck: the storm and the small frights: the bed, the pictures and the shadow (ScareLogic.cs).
#   FuseCheck, SafeCheck, GuestCheck: the power panel, the safe and the guest (FusePanelLogic, SafeLogic, GuestLogic).
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot/../.."
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$web = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.Web.Extensions.dll"
$sim = Get-ChildItem "$root\engine\Assets\Scripts\Sim\*.cs" | ForEach-Object { $_.FullName }
$failed = 0
foreach ($check in "MovementCheck", "WorldCheck", "HandsCheck", "KeysCheck", "BagCheck", "LighterCheck", "WipeCheck", "PianoCheck", "ClockCheck", "PlugCheck", "NailCheck", "RosesCheck", "FurnaceCheck", "ScaresCheck", "FuseCheck", "SafeCheck", "GuestCheck") {
  $out = Join-Path $env:TEMP "haunted-$check.exe"
  & $csc /nologo /optimize /out:$out /reference:$web @sim "$root\engine\Tools\$check.cs"
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
  & $out $root
  if ($LASTEXITCODE -ne 0) { $failed = 1 }
}
exit $failed
