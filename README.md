# Birthday Planetarium VR

A hand-tracked VR journey through the solar system for Meta Quest, built in Unity. It ends with a personal surprise on Earth: an animated avatar, a ring box and a recorded voice message.

No controllers are needed: you point at things and pinch with your bare hands.


## The experience

1. **Intro**: you start in a starry space. A floating board types out a birthday message; pinch **Let's Go** and the stars rush past at warp speed.
2. **Arrival**: you fade in next to the Sun. A floating panel gives your mission: *find the person you want to spend your special day with.*
3. **Planet hopping**: point at any planet and pinch to land on it. You ride along as it orbits the Sun.
4. **Earth**: pinching Earth places you in front of it, and a pop-up asks *"Would you like to enter and find her?"*
5. **The reveal**: sparkles burst on top of Earth and her avatar appears. You land a few metres away and walk across the planet by pointing at the ground and pinching.
6. **The proposal**: when you come close, she waves, kneels, opens a ring box and a voice message plays. A final message floats above her.

## Features

- **Bare-hand interaction** on top of Unity's XR Hands: a steady shoulder-to-knuckle pointer, pinch detection with hysteresis, and fingertip poking for buttons.
- **Planet travel**: stand on top of any planet and follow its orbit; Earth gets a special front view.
- **Walking on a sphere**: ray–sphere targeting, surface-aligned teleporting and a comfortable fade.
- **Procedural avatar animation**: a Humanoid avatar posed from code through Unity's muscle system. She breathes, looks at you, waves, kneels and holds out the ring, all without animation files.
- **Runtime-built props**: the ring box and silver band are generated as meshes in code.
- **Polished world-space UI**: styled panels, typewriter text, floating pop-ups that follow your view, particle sparkles and spatial audio.
- **Editor tooling**: one-click builders that create the scene objects, generate the UI graphics and set up an imported avatar.

## Tech stack

| Area | Used |
| --- | --- |
| Engine | Unity 6 (6000.3.25f1), Universal Render Pipeline |
| VR | OpenXR, Meta Quest via Quest Link |
| Input | XR Hands 1.7, Unity Input System |
| Rig | XR Interaction Toolkit (XR Origin) |
| UI | World-space Canvas, TextMesh Pro |
| Avatar | MetaPerson model (FBX), Unity Humanoid |
| Language | C# |

## Getting started

### Requirements

- Unity **6000.3.25f1** (Unity Hub)
- Meta Quest headset with **Quest Link** (cable or Air Link) and the Meta Horizon Link app on Windows
- Hand tracking enabled on the headset
- Git installed (some packages are pulled from Git URLs)

### Run it

1. Clone the repository and open the folder in Unity Hub.
2. Let Unity import the packages (the first import takes a while).
3. Open `Assets/Planetarium/Scenes/Planetarium/Planetarium.unity`.
4. Connect the headset with Quest Link, put down the controllers, and press **Play**.

### Testing without a headset

Every step has a keyboard shortcut in Play mode:

| Key | Action |
| --- | --- |
| `Space` / `Enter` | Press **Let's Go** in the intro |
| `E` | Jump to Earth |
| `Y` / `N` | Answer the Earth pop-up |
| `K` | Start the proposal |

Without a headset the camera starts high above the floor (the rig's camera offset is set for headset tracking). For keyboard tests, set **XR Origin → Camera Offset → Position Y** to `1.6` while in Play mode.

## Project structure

```
Assets/Planetarium/
├── Scripts/
│   ├── PlanetMotion.cs        spin and orbit for every planet
│   ├── SaturnRing.cs          procedural ring mesh for Saturn
│   ├── HandPlanetHopper.cs    hand pointer, pinch, jumping, following orbits
│   ├── IntroController.cs     intro board, Let's Go button, warp, fade
│   ├── InstructionPanel.cs    mission panel at the spawn point
│   ├── Twinkle.cs             small sparkle animation for UI
│   ├── EarthVisit.cs          Earth pop-up, avatar reveal, walking on Earth
│   ├── AvatarLife.cs          procedural pose: breathing, look-at, wave, kneel
│   └── Proposal.cs            ring box, voice, ending message
├── Editor/
│   ├── IntroSceneBuilder.cs   builds the intro, panels and Earth visit objects
│   ├── AvatarSetup.cs         imports and places the avatar
│   └── VoiceHookup.cs         assigns the voice recording
├── Intro/                     generated UI images, fonts, materials
├── Avatar/                    the MetaPerson avatar model
├── Audio/                     the voice message
└── Scenes/Planetarium/        the main scene
```

### How the scripts connect

```
IntroController ──► HandPlanetHopper ──(Jumped: Earth)──► EarthVisit ──► AvatarLife + Proposal
   intro & warp        planet hopping                      pop-up, reveal,     kneel, ring,
                                                           walking on Earth    voice, message
```

## Customising

Most things can be changed in the Inspector without touching code:

- **Texts**: *Birthday Intro → Message / Button Text*, *Instruction Panel → Message / Post Script*, *Earth Visit → Question / Hint Text*, *My Avatar → Proposal → End Message*.
- **Voice**: drag an audio file onto *My Avatar → Proposal → Voice*.
- **Avatar**: replace the model in `Assets/Planetarium/Avatar/` and run **Tools → Planetarium → Set Up My Avatar**. Adjust height, pose and wave on *Avatar Life*.
- **Ring**: box size, silver colour, shine, glow and sparkles on *Proposal*.
- **Rebuild the scene objects**: **Tools → Planetarium → Add Birthday Intro** (keeps your edited texts).

## Known issues

- The Unity Editor sometimes closes itself while reloading scripts in this setup; save often. Reopening the project loses nothing that was saved.
- Meta XR SDK prints a couple of warnings/errors from its own package code, and a warning when Quest Link isn't running. They don't affect the experience.

## Credits

- Originally set up from the using [VRSYS Core](https://vrsys.gitbook.io/vrsys).
- Hand models: Unity **XR Hands** sample (Hand Visualizer).
- Avatar: created with **MetaPerson Creator** (Avatar SDK).
- Fonts: [Dancing Script](https://fonts.google.com/specimen/Dancing+Script) and [Quicksand](https://fonts.google.com/specimen/Quicksand), SIL Open Font License (licence files in `Assets/Planetarium/Intro/Fonts`).
- Planet and star textures: (https://www.solarsystemscope.com/textures/).
- AI Assisted Coding

## License
MIT License

Copyright (c) 2026 Shivani Rajhance

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.


