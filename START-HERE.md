# Tiptoe Tricks for Windows

This is a Unity source project. Extract the entire folder to a writable location before launching anything. Use Unity Hub to install and activate Unity 2022.3 LTS with Windows desktop build support. The target editor is 2022.3.62f1. Prefer that version for first import.

## Play or build

* To play in the editor, use Add project from disk in Unity Hub. Select the folder containing Assets, Packages and ProjectSettings. Open Assets/Tiptoe.unity, press Play and use the Game view. The camera, house, UI and sound are created at runtime.
* To build from Unity, choose Tiptoe > Build for Windows. Open Build/Windows/TiptoeTricks.exe. Keep the entire Windows output folder together.
* To build and launch without opening the editor manually, close the project in Unity and double-click Build-Windows.cmd. It looks for an installed Unity editor in the default Hub directory, preferring 2022.3. For a custom location drag Unity.exe onto the script. First import can take several minutes. Check WindowsBuild.log in the project folder if it fails.

## Controls

* Click the floor to walk. Double-click to run. Space toggles quiet movement.
* Blue ? drawers supply items. Use red ! targets and wait for Crabtree to use the object. Click an inventory item to locate its prank.
* Green ~ hides Pip. While hidden the clock keeps moving. Use 3x to skip ahead. Click Leave, click a destination or press Space to climb out at normal speed.
* Gold stars activate furniture. Purple plus signs set delayed decoys. Doors open as you approach. Click a closed door to hold it open.
* Click the checklist for all tasks or the rage meter to see Crabtree's plans. Escape pauses and resumes.
* Land the required pranks and leave by the front door, or meet the quota by timeout. Every chapter is available for testing. Progress is saved separately from browser saves.

## Implementation and checks

Simulation.cs runs the game rules, door handling and pathfinding. TiptoeGame.cs handles Unity input, rendering and audio. Assets/Resources/Campaign.json contains all ten levels. Floors and walls are painted backgrounds with separate collision data. Doors, actors, effects and interface elements are rendered separately. To adjust the layout, update the artwork and the corresponding coordinates together.

The C# runtime was compiled against Unity API assemblies outside the Editor. The Unity import, Editor build script, runtime visuals and Windows executable still need verification in Unity. The included logic tests run separately with the .NET 8 SDK from the project root using the command below.

    dotnet run --project Verification/Sim.csproj

The bot tries multiple routes with empty pockets, collects supplies, arms pranks, hides and wins by timeout. Other checks cover pre-armed activities, all 39 doors in both directions and three ways of leaving every hiding spot. The isolated traversal checks suppress detection. They do not test screen input or frame rate.
