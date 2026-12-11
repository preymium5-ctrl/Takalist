# CRAZY TAKAS — a first-person horror game (Unity HDRP + Blender)

You drive into the woods at night in a blizzard. The radio talks about a killer called **Crazy Takas**. Then your car dies near an abandoned mansion. Read the newspaper pinned by the door and go inside. The door slams shut behind you.

**Goal:** collect **6 gasoline cans** (2 per generator) and start the **3 generators**. That powers the main door, and the **main key** then appears in a random room. Unlock the door and escape.

Every generator you start is loud, and each one makes Crazy Takas angrier: he gets faster, sharper, and roams closer to you. You'll hear his echoing howl from far away. Up close you'll hear his breathing, and his scream when he spots you.

---

## Play in the browser (web version, Three.js)

**Play online:** https://takalist.vercel.app (source: https://github.com/preymium5-ctrl/Takalist). Every push to `main` redeploys it automatically on Vercel (root directory `Web`, Vite preset).

The game also runs as an HTML/WebGL game, with no Unity needed. It uses the same models, textures and sounds, and the same mansion, monster AI and story.

**Easiest way:** double-click **`Play Crazy Takas.bat`** in this folder. Your browser opens the game at `http://localhost:5173`. Keep the black window open while you play.

By hand, in PowerShell:

```powershell
cd "F:\Jakartas Takalist\Web"
npm install
npm run dev
```

Then open http://localhost:5173 in **Chrome or Edge**. Headphones are recommended.

- Opening `Web/index.html` by double-click does **not** work. Browsers block 3D games loaded from `file://`, so it has to be served (the .bat does that).
- Graphics: click **High / Medium / Low** on the start screen or in the pause menu (ESC). The change applies at once and is remembered. High adds anti-aliasing and sharper shadows; Low turns off shadows and glow for weak laptops.
- The mouse cursor is hidden while you play. It comes back in the pause menu, the newspaper and the end screens.
- Controls: WASD move, mouse look, SHIFT sprint, **C** crouch, **E** interact (hold for generators and the door), **F** or right-click flashlight, ESC pause, SPACE skip the drive, R retry.
- **Publish it online:** `npm run build` writes a self-contained `Web/dist` folder (about 88 MB). Upload that folder to any static host (itch.io as an "HTML" game, Netlify, GitHub Pages...).
- Source code is in `Web/src`: `main.js` (renderer, loop), `intro.js`, `mansion.js`, `takas.js` (AI, pathfinding, procedural animation), `player.js`, `items.js`, `audio.js` (sound, music and voice playback), `hud.js`, `assets.js`, `world.js`.
- To re-export the assets after changing the Blender files: `blender -b -P Blender/export_web.py`, then `python Tools/web_textures.py`.

### Sound, music and voices (ElevenLabs)

Every sound effect, the three music loops (night drive, mansion, chase) and all voice acting were generated in **ElevenLabs**: Sound Effects for SFX and music, Text to Speech (Eleven v4) for voices.

- Voices: the radio newsreader is *Daniel*, the protagonist *Roger*, the narrator *Brian*, and Crazy Takas's whispered taunts *Callum*.
- Raw downloads live in `Web/audio_raw` (`vo/` holds the voice lines). `python -I Tools/process_audio.py` trims them, splits footsteps and creaks into single hits, matches loudness, and writes the game files plus `manifest.json` to `Web/public/assets/audio`.
- `Tools/grab_audio.sh` and `Tools/grab_vo.sh` move new ElevenLabs downloads from the Chrome download folder (`D:\Downloads`) into `Web/audio_raw`.
- To replace a sound, drop a new mp3 with the same name into `Web/audio_raw` and run the script again. If a clip is missing, the game falls back to its old synthesized sound.
- Subtitles and voice lines are matched in `Web/src/audio.js` (`LINES`). Edit a subtitle there and in the level script together.

Compared with the Unity HDRP version, the web version has no true volumetric fog, and only the flashlight (and the moon outside) cast real-time shadows. The models, PBR textures, lighting mood, fog, bloom and film grain are the same.

---

## 1. One-time setup

1. Install **Unity Hub** from https://unity.com/download, then install **Unity 6 LTS** (6000.x) from the Hub.
2. In Unity Hub, click **New project**, pick the **3D (HDRP)** template ("High Definition 3D"), name it e.g. `CrazyTakasGame`, and create it.
   - If Unity asks about the **HDRP Wizard**, click **Fix All**.
3. Close Unity. Copy the folder
   `F:\Jakartas Takalist\Unity\CrazyTakas`
   into the new project's `Assets` folder, so you end up with `CrazyTakasGame/Assets/CrazyTakas/...`.
4. Open the project again and wait for the import to finish. The first import takes a few minutes because of the 4K textures.
5. In the top menu, choose **Crazy Takas → Build Game (materials + both scenes)**.
   This sets up the importers, creates all the HDRP materials, builds the **Intro** and **Mansion** scenes, and adds them to Build Settings.
6. Open `Assets/CrazyTakas/Scenes/Intro.unity` and press **Play**.

> Tip: the HDRP sample scene that comes with the template can be deleted.
> If the editor asks to switch the **Active Input Handling**, choose **Both**. The game supports both input systems.

## 2. Controls

| Key | Action |
|---|---|
| WASD | move |
| Mouse | look |
| Shift | sprint (limited stamina) |
| Ctrl / C | crouch (quiet, harder to see) |
| E / Left mouse | interact. **Hold** for pouring gasoline, pulling the starter cord and unlocking the door |
| F / Right mouse | flashlight on/off (the battery drains, so look for spare batteries) |
| Esc / P | pause (mouse sensitivity, restart, quit) |
| Space / Enter | skip the driving cutscene |
| R | retry after death / play again |

## 3. How to survive

- You can carry **2 cans** at a time. Pour both into one generator, then hold E to pull the cord.
- Sprinting is loud and crouching is quiet. Takas **hears** footsteps and **sees** your flashlight beam from further away.
- Hide in the tall **wardrobes**, but **not** while he's watching you. If he sees you get in, he drags you out.
- When he's close, your flashlight flickers and your heartbeat gets louder.
- The lights in each wing only come back on when that wing's generator runs. The kitchen generator is in the **pantry**, the lab generator is in the **laboratory** (where he sleeps at the start), and the third is in the **parlor**.

## 4. What's in the folder

```
F:\Jakartas Takalist
├─ Blender\             build scripts (run headless) + .blend files + preview renders
│  ├─ build_takas.py     realistic Crazy Takas (sculpt, bake, rig, accessories)
│  ├─ build_models.py    car, mansion exterior, pine + dead trees, main key
│  └─ build_newspaper.py the newspaper page with Takas' photo
├─ Tools\
│  ├─ fetch_polyhaven.py downloads the CC0 Poly Haven models/textures/HDRI
│  └─ age_newspaper.py   ages the newspaper (stains, blood, folds)
└─ Unity\CrazyTakas\    copy this into Assets/
   ├─ Models\            FBX from Blender (+ Takas' 4K baked textures)
   ├─ PolyHaven\         furniture, generator, jerrycans, textures, night HDRI
   │                     (not in the GitHub repo: run `python Tools/fetch_polyhaven.py` to download it)
   ├─ Resources\         Newspaper.png
   ├─ Scripts\           game code (player, flashlight, Takas AI + procedural animation, ...)
   └─ Editor\            the "Crazy Takas" menu that builds everything
```

All sound is generated in code (`SoundSynth.cs`), including the howl, breathing, scream, generators, radio and wind, so there are no audio files.

## 5. Tuning and troubleshooting

- **Too dark or too bright:** select **PostFX + Sky Volume** in the scene and change **Exposure → Limit Min/Max** or **Compensation**. Lamp brightness is on each `PoweredLight` (lumens). The flashlight is `Flashlight.onIntensity`.
- **Takas walks backwards or sideways:** select `CrazyTakas` and set **TakasAnimator → Extra Yaw** to 180 (or ±90). He detects his facing from the rig automatically, so this should be rare.
- **Pink materials:** the project isn't using HDRP. Re-create it from the **3D (HDRP)** template.
- **Takas doesn't move:** check the Console for `RuntimeNavMesh: baked from N colliders`. The NavMesh is baked when the scene starts, so no extra package is needed.
- **Difficulty:** `TakasAI` has `dormantTime`, `walkSpeed`, `chaseSpeed`, `sightRange` and `killDistance`. `GameManager` has the gas and battery counts.
- After editing the builder or swapping models, run **Crazy Takas → Rebuild Mansion scene only** (or the Intro one).

## 6. Re-running the Blender side (optional)

Blender 5.2 runs headless from a terminal in `F:\Jakartas Takalist\Blender`:

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b -P build_takas.py
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b -P build_models.py -- key trees car mansion
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b -P build_newspaper.py
```
```powershell
python ..\Tools\age_newspaper.py
```

After re-exporting, go back to Unity and run the **Build Game** menu again.

## 7. Credits

- Models, textures and the night HDRI: **Poly Haven** (CC0), https://polyhaven.com
- Crazy Takas body base: **Blender Human Base Meshes** (CC0), https://www.blender.org
- Sound effects, music and voices (web version): generated with **ElevenLabs**, https://elevenlabs.io. They were made on a Free plan, which has no commercial license and requires crediting ElevenLabs. Upgrade to a paid plan and regenerate before selling or monetizing the game.
- Everything else (the Takas sculpt and rig, the car, the mansion exterior, the newspaper, all code and the procedural fallback audio) was made for this project.

*Crazy Takas is an original character. This is a fan-style horror game inspired by the genre of games like The Joy of Creation, and it contains no assets from them.*
