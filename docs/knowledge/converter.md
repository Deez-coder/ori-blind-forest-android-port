# The converter

## Pitfalls

### Scene bundles written outside Unity: the editor accepts what the phone player rejects (2026-12-09)

A converted level loaded fine in the editor but crashed (SIGSEGV) or lost its scripts on the phone, three times over:
a template scene bundle that depended on another bundle (dangling `PreloadData` entries), MonoScripts in the scene file
instead of `.sharedAssets`, and 64-bit hash-like object IDs in the scene file (Unity numbers scene objects 1, 2, 3...).
Mirror what Unity's own scene bundles look like, and always test on the device: an editor pass proves little here.
Also: my phone test script first missed the crash (it waited for a "done" line); it now stops and says so when the
process dies.

### Copying another file's prefab into each level pulls in the whole game (2026-12-09)

Following references out of a level and copying each referenced prefab hierarchy turned 25 references into 600
hierarchies (the player, the game controller, menus: prefab fields reference more prefabs). Shared files need their own
bundles, referenced by the levels, as Unity's own builds do with sharedassetsN.assets.

### Template objects outlive their use (2026-12-09)

Adding prototypes to the template scene (Camera, Rigidbody, joints) left them in every converted scene file as
"dangling" components: the scene file used to drop only the classes it knew. Keep a list of what to keep (scene
settings), not of what to remove.

### "Not compatible with this newer version of the Unity runtime": the AssetBundle object was not at path ID 1 (2026-12-10)

A bundle whose objects keep their source path IDs was refused with this message: a source Material had path ID 1, the
ID of the bundle's own AssetBundle object. (First blamed on load order; bundles in fact load in any order.)

### Scripts missing on objects of other bundles: the scene's PreloadData was empty (2026-12-10)

MonoBehaviours outside the scene file lose their script when they load only because a reference is followed. List
everything the scene reaches in the scene bundle's `PreloadData`, MonoScripts first. A check that only counts missing
scripts in the scene itself does not see this: count the log's "referenced script" lines.

### Converted objects pointing at objects not converted yet

A converter that fills in each object while walking the tree silently drops references further down it (930 joints lost their connected body, found only when a
tester couldn't pass the first lake). Give every object its ID first, fill them in after, and count references before and after.

### Mono.Cecil in a .NET 8 tool: typeof() imports System.Private.CoreLib (2026-12-09)

`module.ImportReference(typeof(byte[]))` made the patched game DLL reference System.Private.CoreLib 8.0, which the
phone doesn't have. The resolver check passed because Cecil's DefaultAssemblyResolver also searches the tool's own
.NET runtime. Build types from `module.TypeSystem` (or `new TypeReference(..., module.TypeSystem.CoreLibrary)`);
`ilcheck` now flags any reference that resolves outside the given dirs. Also: C# source can't tell a field from a
property, compiled IL can (the Compat `Particle` had fields; the game calls `get_position`).

### .NET on Android: no OpenSSL, no .NET folder (2026-12-10)

A NativeAOT program aborts with "Cannot get required symbol ... from libssl" at the first MD5/SHA call, libraries included, and
Mono.Cecil can't resolve `netstandard`/`mscorlib` from a .NET install that isn't there. Both work on the PC and hide until the
phone. Own hashes (`Hashes.cs`); give Cecil's resolver every folder; `netstandard.dll` next to the compat layouts.

## Code fixes without a new setup (2026-12-11)

`CodeUpdate.cs` (`codeupdate <dlls dir>`) patches the installed `Assembly-CSharp.dll` again; `dlls/code.txt` holds `CodeVersion`, which must equal `InstallService.CODE`.
The launcher runs it at Play when they differ. Each fix must be idempotent. Data changes still need `Install.Format`. Confirmed on the S24 Ultra.
