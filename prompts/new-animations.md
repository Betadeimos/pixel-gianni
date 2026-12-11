# Prompts for new Gianni animations

Paste each prompt into the same ChatGPT conversation that made the first sprite sheet.
Run them one at a time: one sheet per message.
After each sheet, send: `turn into a png with no background`

Save the results in the project folder as:
- `Gianni Sheet 2.png`
- `Gianni Sheet 3.png`

---

## Sheet 2: personality

```
create a second sprite sheet for the same cat character, matching the first sheet exactly: same character design, same size and scale of the cat inside each cell, same cell size, same pixel density, same colors, same soft shading, same three-quarter side perspective facing right. the cat must look like it was cut from the same sheet as the first one.

arrange it in the same clean 4-column by 8-row grid, exactly four frames per animation, one animation per row, in this order:

1. turning around: starts facing right in the usual three-quarter view, turns toward the viewer, and ends facing left in a mirrored three-quarter view
2. sitting idle: sitting calmly, tail slowly swishing, one ear twitch and a slow blink, seamless loop
3. kneading ("making biscuits"): lying in a loaf pose, front paws alternately pressing down, eyes closed and blissful, seamless loop
4. paw swat: crouched and playful, raises one front paw and bats forward at something, then brings it back
5. yawning: sitting, mouth opening wide with eyes squeezed shut, then closing again
6. belly-up roll: lying on its back, belly up, paws loosely in the air, playful wiggle, seamless loop
7. sleeping on its side: stretched out on its side, eyes closed, slow breathing, seamless loop
8. being held up: dangling as if lifted by the scruff, body relaxed, legs hanging down, slight sway, seamless loop

keep all frames bottom-aligned on the same invisible ground line, except row 8 which hangs freely. fully transparent background. no floor, shadows, text, labels, grid lines, borders or other objects. exactly 32 sprites.
```

---

## Sheet 3: movement and world

```
create a third sprite sheet for the same cat character, matching the first sheet exactly: same character design, same size and scale of the cat inside each cell, same cell size, same pixel density, same colors, same soft shading, same three-quarter side perspective facing right.

arrange it in the same clean 4-column by 8-row grid, exactly four frames per row, in this order:

1. walking, frames 1-4 of an 8-frame walk cycle
2. walking, frames 5-8 of the same 8-frame walk cycle (rows 1 and 2 together form one smooth seamless loop)
3. climbing up a vertical wall: the wall is just to the right of the cat (do not draw it), body vertical, head up, front paws reaching up and hind paws pushing, seamless loop
4. pulling up onto a ledge: front paws hooked over an edge at the top of the cell, hind legs scrambling, then hauling the body up and over
5. falling: surprised, eyes wide, legs spread out, tail up, seamless loop
6. eating: standing with the head lowered to the ground, chewing, small head bob, seamless loop (no bowl or food visible)
7. looking up: sitting, head tilted up at something above, ears perked, small curious head movements, seamless loop
8. meowing: sitting, mouth opening for a meow and closing again

keep all frames bottom-aligned on the same invisible ground line, except rows 3, 4 and 5. fully transparent background. no floor, wall, shadows, text, labels, grid lines, borders or other objects. exactly 32 sprites.
```
