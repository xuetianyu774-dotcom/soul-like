# Procedural audio

Every sound effect and the boss music in this project are synthesized from scratch with Python
(numpy + scipy). No recorded or downloaded audio is used.

| Script | Generates |
|---|---|
| `synth_sfx.py` | Swings, block, guard break, kick, roll, deaths, heal, bonfire, doors, fog gate, souls, ambience |
| `synth_hits.py` | Hit sounds by material: bone (skeletons), flesh, metal |
| `synth_backstab.py` | Skeleton backstab: blade scraping through bone, cracks, sub impact, debris |
| `synth_steps_pipe.py` | Footsteps on stone, climbing a metal pipe (ladder) |
| `synth_bow.py` | Skeleton archer: bow draw creak (stick-slip friction), release, arrow hitting stone |
| `synth_boss.py` | Boss roar, shockwave, victory gong, two-layer boss music loop (phase 1 / phase 2) |

Run from this folder (Python 3, `pip install numpy scipy`):

```
python synth_sfx.py          "../../Assets/Resources/SFX"
python synth_hits.py         "../../Assets/Resources/SFX"
python synth_backstab.py     "../../Assets/Resources/SFX"
python synth_steps_pipe.py   "../../Assets/Resources/SFX"
python synth_bow.py          "../../Assets/Resources/SFX"
python synth_boss.py         "../../Assets/Resources/SFX" "../../Assets/Resources/Music"
```

Note: `synth_steps_pipe.py` replaces the footsteps made by `synth_sfx.py`, so run it after `synth_sfx.py`.

Techniques: modal synthesis (inharmonic partials for bone / metal / pipes), filtered noise,
pitch-swept sines for impacts, formant-filtered sawtooth for the roar, convolution reverb,
and seamless loops made by wrapping the reverb tail back to the start.
