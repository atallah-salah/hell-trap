# Tiptoe Tricks

A top-down stealth puzzle game built in Unity and C#. Guide Pip Quill through ten houses, collect supplies, set pranks and escape before Mr. Horace Crabtree catches you. Watch his thought bubble and listen for Biscuit, the sleeping bulldog.

**Target** · Windows x64 · Unity 2022.3.62f1 · Landscape · Mouse and keyboard

**Build status** · The C# gameplay code compiled against Unity API assemblies outside the Editor. Automated simulations cleared all ten chapters. Unity import, live controls, rendering and the Windows build still need verification in the Editor. The source archive includes a build script. It does not include a compiled Windows player.

## Quick start

1. Extract the whole project to a writable folder. The project root contains `Assets`, `Packages`, `ProjectSettings` and `Build-Windows.cmd`. Place this README there.
2. Install and activate **Unity 2022.3.62f1** through Unity Hub with Windows desktop build support.
3. In Unity Hub, choose **Add project from disk** and select the project root.
4. Open [Assets/Tiptoe.unity](Assets/Tiptoe.unity). Press **Play** and focus the **Game** view. The camera, interface and game world appear at runtime.
5. Select **Chapters → Bubble Trouble → Start** to try the bathroom and bedroom layout. All chapters are selectable in this edition.

### Build a Windows player

| Method | Steps |
| --- | --- |
| Unity Editor | Choose **Tiptoe → Build for Windows**. Open `Build/Windows/TiptoeTricks.exe` when the build completes. |
| Windows script | Close the project in Unity, then double-click [Build-Windows.cmd](Build-Windows.cmd). It builds and launches the game. |
| Custom Editor location | Drag the desired `Unity.exe` onto the script or use the PowerShell command below from the project root. |

```powershell
.\Build-Windows.cmd "C:\Program Files\Unity\Hub\Editor\2022.3.62f1\Editor\Unity.exe"
```

The script checks its argument, then the `UNITY_EDITOR` environment variable, then default Hub installations. It prefers 2022.3 and can fall back to Unity 6. Pass an explicit path to control which Editor opens the project. **Keep the entire `Build/Windows` folder together** when moving the game to another machine.

## How to play

**Search → Set → Wait → Escape.** A prank scores when Crabtree triggers it. A ready trap alone does not count toward the exit quota.

| Control or marker | Action |
| --- | --- |
| Click the floor | Walk to a reachable point. Doors on the route open automatically. |
| Double-click nearby | Run while Tiptoe is off. Running attracts attention from farther away. |
| Space or Tiptoe | Toggle quiet movement. While hidden, Space makes Pip climb out. |
| Blue `?` | Search for supplies. A single search can supply several pranks. |
| Red `!` | Set a prank. If you lack its item, look for the highlighted drawer. |
| Inventory item | Highlight its prank location. |
| Green `~` | Climb into a hiding place. Wait for the **Hidden** message. |
| **Leave**, Space or click the floor | Climb out. Clicking the floor also queues a destination. |
| **3×** while hidden | Speed up the whole simulation, including the level clock. **1×** returns to normal speed. |
| Purple `+` | Set a decoy. It rings after 2.5 seconds and can be reused after 9 seconds. |
| Gold star on furniture | Activate a local effect or create a distraction. |
| Closed door | Click to hold it open for four seconds. |
| Checklist or rage meter | Inspect all tasks or Crabtree’s upcoming activities. Both panels pause the simulation. |
| Escape | Pause, resume or close an open task or plan panel. |

### First prank in Bubble Trouble

1. Click the blue **?** by the chest at the foot of the bedroom bed. This supplies the bathroom pranks, including soap.
2. Click the red **!** for **Soap the floor** in the bathroom. Stay in place until Pip finishes the 1.35-second setup.
3. Move away or hide. Open the rage meter to check when Crabtree plans to wash up. Resume play so his routine advances.
4. Search the bathroom’s blue **?** for bedroom supplies. Try **Spider in bed** before his nap.
5. Once two pranks have landed, click **EXIT** at the front door. Alternatively, stay to attempt all six.

### Stealth and distractions

- Walls and closed doors block sight and reduce sound. Tiptoe eliminates footstep noise and shortens detection range. Pip can still be seen.
- Crabtree investigates sounds and chases Pip when suspicion fills. His field of view widens while angry. He sees less far in Midnight Snack.
- Noisy movement near Biscuit can trigger barking. The **Treats in slippers** prank sends Biscuit after Crabtree.
- TVs, running water, washers and motors can mask footsteps. Foam, cold air and lights reduce sight. Bouncy objects, books and toy trains slow Crabtree. These furniture effects last ten seconds.
- Hiding keeps the clock and household moving. Leaving clears fast-forward and the previous path. The climb-out animation lasts 0.42 seconds.

## Campaign

| Chapter | Required / total | Time | First activity |
| --- | ---: | ---: | --- |
| 1. Breakfast Ambush | 2 / 5 | 3:20 | Watch TV |
| 2. Bubble Trouble | 2 / 6 | 3:34 | Brush teeth |
| 3. Movie Night | 3 / 6 | 3:48 | Watch TV |
| 4. Laundry Day | 3 / 5 | 3:33 | Do laundry |
| 5. Nap Attack | 4 / 7 | 4:11 | Take a nap |
| 6. Garage Grumbles | 4 / 6 | 4:26 | Fix the car |
| 7. Dinner Party Disaster | 4 / 7 | 4:28 | Have dinner |
| 8. Gnome Wars | 4 / 7 | 5:23 | Tend the garden |
| 9. Midnight Snack | 4 / 8 | 5:37 | Take a nap |
| 10. Grand Finale | 5 / 10 | 6:51 | Watch TV |

### Scoring and saves

- Each landed prank earns **100 points**. A follow-up while the 15-second combo timer is active earns **150 points** and restarts the timer.
- With `N` available pranks, the maximum score is `150 × N − 50`. Audience rating equals score divided by that maximum.
- Winning grants one star. Ratings of at least 60% earn two stars and at least 90% earn three.
- Reach the quota and use the exit, or meet the quota before time expires. Landing every prank wins immediately. Getting caught loses the level even after the exit opens.
- Unity stores the best result for each chapter in `PlayerPrefs` under `stars0` through `stars9`. The sound preference uses `mute`. Browser progress is separate.

## Developer guide

| Project file | Responsibility |
| --- | --- |
| [Tiptoe.unity](Assets/Tiptoe.unity) | Startup scene containing the game controller. |
| [TiptoeGame.cs](Assets/TiptoeGame.cs) | Runtime setup, screens, mouse and keyboard input, sprite animation, generated audio and saves. |
| [Simulation.cs](Assets/Simulation.cs) | Navigation, actor movement, hearing, sight, daily routines, doors, hiding, scoring and win conditions. |
| [Campaign.json](Assets/Resources/Campaign.json) | Chapter layouts, collision geometry, spawns, routines, supplies and interaction points. |
| [Resources](Assets/Resources/) | Painted houses, actor frames, poses, props, fonts, icons and UI artwork. |
| [LaptopBuild.cs](Assets/Editor/LaptopBuild.cs) | Windows build command and texture import settings. |
| [Verification](Verification/) | Standalone C# simulation tests and [recorded results](Verification/results.txt). |

### Change a room or doorway

The game uses **2.5D painted backgrounds**. Walls and floors are baked into each house image. Doors, actors, markers and effects are drawn separately. Moving a wall in the painting does not update collision geometry.

1. Match the chapter to its zero-based background key. Breakfast Ambush uses `house0`, Bubble Trouble uses `house1`, and Grand Finale uses `house9`.
2. Use the **1280 × 720** logical coordinate system, with the origin at the top left. X increases rightward and Y increases downward. Convert image pixels by multiplying X by `1280 / imageWidth` and Y by `720 / imageHeight`.
3. Update `rooms` and `halls` for the floor area, `walls` for sight barriers and `blocks` for movement clearance. The navigation grid uses 12-unit spacing.
4. Align each door’s center, `vertical` orientation, swing `sign` and `solid` rectangle with the painted gap. Keep both approaches clear. Check spawns, hiding spots and activity stops nearby.
5. Run the tests and walk through the opening from both sides in the Game view. Inspect the swing, feet and wall edges at normal speed.

### Change a prank or routine

A working prank links three records in the same chapter of `Campaign.json`.

1. A `!` hotspot gives the prank an `id`, coordinates, label and item.
2. A `?` hotspot includes that ID in `contains` so Pip can collect the supply.
3. A routine entry includes the same ID in `uses`. Its `at` value is the trigger time in seconds after the activity starts. Keep it within the activity’s `duration`.

For example, Bubble Trouble uses ID **5** for soap. The bedroom search spot supplies it, and the bath activity checks it after **0.8 seconds**. When adding a new ID, provide matching `item<ID>` artwork and check the checklist, inventory and chapter quota.

## Verification

The optional logic tests require the **.NET 8 SDK**. Run the following from the project root.

```powershell
dotnet run --project Verification/Sim.csproj
```

The recorded runs cleared all ten chapters from empty inventories using multiple attempts. Separate checks triggered every pre-armed prank, crossed 39 doors in both directions and performed 138 hide-and-leave cycles across 46 spots. Isolated traversal tests suppress detection. These checks cannot confirm Unity rendering, mouse hit areas, audio or frame rate.

### Manual smoke test

- [ ] Start Bubble Trouble. Confirm the bedroom chest supplies soap and the bathroom doorway is clear of the sinks.
- [ ] Enter a hiding spot, enable 3× and watch the clock. Leave with Space. Repeat using **Leave** and a floor click. Confirm normal speed returns each time.
- [ ] Open and close the task and plan panels. Confirm Crabtree resumes his routine.
- [ ] Finish a chapter, reopen the game and confirm the best star count persists.
- [ ] Run the Windows player outside the Editor and check window resizing, audio and input.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Hub cannot find the project | Extract the ZIP fully and select the folder directly containing `Assets`, `Packages` and `ProjectSettings`. |
| Build script exits or reports a failure | Close the same project in Unity, confirm the Editor path and license, then read the first error in `WindowsBuild.log` at the project root. |
| Scene looks empty | Open `Assets/Tiptoe.unity`, press Play and switch to Game view. Check the Console for startup errors. |
| Pip seems stuck while hiding | Close any pause, checklist or plan overlay. Focus the Game view, then press Space or click **Leave**. Check that the timer advances. If the issue persists, record the chapter, hiding spot, speed and first Console error. |
| A prank stays ready | Check Crabtree’s plans. If the trigger time passed before the trap was set, wait for his next visit. |
| A character crosses a painted wall | Compare the background with `blocks`, `walls` and the door’s `solid` bounds. Check the 1280 × 720 conversion before changing movement code. |

