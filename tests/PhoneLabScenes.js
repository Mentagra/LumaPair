'use strict';

// Deterministic synthetic photographs. This renderer knows the display drawing
// (100 units, inset by 12 and 20), never the detector's masks or thresholds.
// The expected RGB triplets are the camera response before spatial artifacts.
const pink = [255, 16, 96], turquoise = [0, 245, 208];
const clamp = x => Math.min(255, Math.max(0, Math.round(x)));
const flat = x => [x, x, x];
const flatSleeve = [45, 39, 36];
function random(seed) {
    let state = seed >>> 0;
    return () => {
        state = (Math.imul(state, 1664525) + 1013904223) >>> 0;
        return state / 4294967296;
    };
}

// Deliberately vary the white point of the frame *and* the center. Black
// level, white balance and contrast are in display-referred byte units.
function paint(mark) {
    function camera(rgb) {
        return rgb.map((c, i) => clamp(mark.black + c * mark.balance[i] * mark.contrast));
    }
    const ink = mark.role === 0 ? pink : turquoise;
    const gray = 0.213 * ink[0] + 0.715 * ink[1] + 0.072 * ink[2];
    mark.center = camera(mark.gray);
    mark.frame = camera(ink.map(c => gray + (c - gray) * mark.saturation));
    mark.band = camera(flat(16));
    mark.base = camera(flat(38));
}

function draw(photo, mark) {
    const { width, height, pixels } = photo;
    const { x, y, size, angle, aspect, skew, pan, tilt, fault } = mark;
    const c = Math.cos(angle), s = Math.sin(angle);
    const extent = Math.ceil(size * 1.25);
    for (let j = Math.max(0, Math.floor(y - extent)); j < Math.min(height, y + extent); j++) {
        for (let i = Math.max(0, Math.floor(x - extent)); i < Math.min(width, x + extent); i++) {
            // Inverse of a planar projection followed by camera roll.
            const a = (i + 0.5 - x) / size, b = (j + 0.5 - y) / size;
            const q = b * c - a * s, p = (a * c + b * s - skew * q) / aspect;
            const divisor = 1 - pan * p - tilt * q;
            if (divisor <= 0) continue;
            const u = p / divisor, v = q / divisor;
            const d = fault === 'round' ? Math.hypot(u, v) : Math.max(Math.abs(u), Math.abs(v));
            if (d >= 0.55) continue;
            let rgb = mark.base;
            if (d < 0.5) {
                if (d < 0.30) rgb = mark.center;
                else if (d < 0.38) rgb = mark.band;
                else if (fault !== 'no-edge' || v > -0.38) rgb = mark.frame;
                if (fault === 'gap' && u > 0.38 && Math.abs(v) < 0.052) rgb = mark.base;
                if (fault === 'card') rgb = d > 0.38 ? mark.frame : mark.center;
                if (fault === 'solid') rgb = mark.frame;
                if (fault === 'sleeve' && u < -0.23 && v > 0.23) rgb = flatSleeve;
            }
            const glint = fault === 'glare' ? 58 * Math.exp(-(u * u + v * v) * 46) : 0;
            const reflection = fault === 'hotspot' && d < 0.155 ? 33 : 0;
            const shade = fault === 'shade' && d < 0.30 && u < 0 ? -47 : 0;
            const falloff = fault === 'falloff' && d < 0.30 ? -Math.min(10, 42 * d) : 0;
            const pwm = mark.pwm * Math.sin(j * 0.72 + i * 0.085 + mark.phase);
            const bias = glint + reflection + shade + pwm + falloff;
            const index = (j * width + i) * 4;
            for (let k = 0; k < 3; k++) pixels[index + k] = rgb[k] + bias;
        }
    }
}

function blur(photo, radius) {
    // Separable defocus approximation. Samples outside the photo extend the
    // nearest edge, so a cropped target cannot leak onto the opposite side.
    const { width, height, pixels } = photo;
    const scratch = new Uint8ClampedArray(pixels.length);
    for (const [src, dst, stride, across, lines, pitch] of [
        [pixels, scratch, 4, width, height, width * 4],
        [scratch, pixels, width * 4, height, width, 4]
    ]) {
        for (let j = 0; j < lines; j++) {
            for (let k = 0; k < 3; k++) {
                const start = j * pitch + k;
                let sum = 0;
                for (let i = -radius; i <= radius; i++) sum += src[start + stride * Math.max(0, i)];
                for (let i = 0; i < across; i++) {
                    dst[start + stride * i] = sum / (2 * radius + 1);
                    sum += src[start + stride * Math.min(across - 1, i + radius + 1)] -
                        src[start + stride * Math.max(0, i - radius)];
                }
            }
        }
    }
}

function render(scene) {
    const { width, height, marks, clutter, seed, noise, defocus } = scene;
    const rng = random(seed);
    const pixels = new Uint8ClampedArray(width * height * 4);
    const photo = { width, height, pixels };
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            const i = (y * width + x) * 4;
            pixels[i] = pixels[i + 1] = pixels[i + 2] = 44 + (x + y) * 0.03;
            pixels[i + 3] = 255;
        }
    }
    if (clutter) {
        // Text, icons and pale windows mingle with frame-colored rectangles.
        const palette = [pink, turquoise, flat(234), flat(24), flat(115), [182, 116, 60]];
        for (let n = 0; n < 210; n++) {
            const x = Math.floor(rng() * width), y = Math.floor(rng() * height);
            const w = 5 + Math.floor(rng() * 76), h = n % 3 ? 3 : 6 + Math.floor(rng() * 57);
            const color = palette[n % palette.length];
            for (let j = y; j < Math.min(height, y + h); j++)
                for (let i = x; i < Math.min(width, x + w); i++)
                    pixels.set(color, (j * width + i) * 4);
        }
    }
    for (const mark of marks) draw(photo, mark);
    if (defocus) blur(photo, defocus);
    if (noise) {
        for (let i = 0; i < pixels.length; i += 4) {
            const common = noise * (rng() + rng() - 1);
            for (let k = 0; k < 3; k++) pixels[i + k] += common + noise * (rng() - 0.5);
        }
    }
    return photo;
}

function scene(group, variant, accepted, configure, seedOffset, large) {
    const seed = [...group].reduce((s, c) => Math.imul(31, s) + c.charCodeAt(0),
        719 + variant + Math.imul(101, seedOffset));
    const rng = random(seed);
    const vertical = variant % 3 === 1;
    const width = vertical ? 288 : 480, height = vertical ? 480 : 288;
    const roll = (variant * 67 + 3 + (seedOffset % 360) * 17) * Math.PI / 180;
    const marks = [0, 1].map(role => {
        const left = Boolean((variant % 2) ^ role);
        const axis = (left ? 119 : 361) + 9 * (rng() - 0.5);
        const other = 144 + 35 * (rng() - 0.5);
        return {
            role, x: vertical ? other : axis, y: vertical ? axis : other,
            angle: roll + (rng() - 0.5) * 0.22, size: 84 + rng() * 37,
            aspect: 0.8 + rng() * 0.2, skew: 0, pan: 0, tilt: 0,
            saturation: 1, black: 0, contrast: 1, balance: [1, 1, 1],
            gray: role ? [145, 129, 124] : [128, 132, 147],
            phase: rng() * Math.PI * 2, pwm: 0
        };
    });
    const result = { group, name: group + '/' + variant, seed, width, height, marks,
        noise: 3, defocus: 0, clutter: false, accepted };
    configure(result, marks, variant);
    // Exercise the 1920-pixel mobile canvas and its two-pixel scan stride.
    // The smaller lab uses the same framing in a 480-pixel preview.
    if (large) {
        result.width *= 4;
        result.height *= 4;
        result.defocus *= 4;
        for (const m of result.marks) {
            m.x *= 4;
            m.y *= 4;
            m.size *= 4;
        }
    }
    for (const m of result.marks) paint(m);
    return result;
}

function* scenes(seedOffset = 0, large = false) {
    const positives = {
        rotation() {},
        perspective(s, marks, i) {
            for (const m of marks) Object.assign(m, {
                aspect: 0.58 + i * 0.053, pan: m.role ? 0.29 : -0.30, tilt: 0.14, skew: 0.12
            });
        },
        distant(s, marks, i) {
            marks[0].size = 33 + i * 3;
            marks[1].size = 44 + i * 5;
            s.defocus = 1;
        },
        defocus(s, marks, i) { s.defocus = 3 + i % 3; },
        dim(s, marks) {
            for (const m of marks) Object.assign(m, { black: 3, contrast: 0.37 });
            s.noise = 7;
        },
        lifted(s, marks, i) {
            for (const m of marks) Object.assign(m, { black: 81 + i * 4, contrast: 0.58 });
            s.defocus = 1;
        },
        whiteBalance(s, marks, i) {
            for (const m of marks) {
                m.balance = i % 2 ? [0.90, 1, 1.15] : [1.13, 1, 0.91];
                m.saturation = 0.30;
            }
        },
        pwm(s, marks) { for (const m of marks) m.pwm = 9; },
        clutter(s) { s.clutter = true; },
        dropout(s, marks) { for (const m of marks) m.fault = 'gap'; },
        mixed(s, marks, i) {
            Object.assign(s, { noise: 6, defocus: 2, clutter: true });
            for (const m of marks) Object.assign(m, {
                saturation: 0.53, black: 39, contrast: 0.69, size: 64 + i * 7,
                pan: -0.23, tilt: 0.17, skew: 0.1, pwm: 6,
                aspect: m.role ? 0.76 : 0.89, balance: [0.93, 1, 1.07]
            });
        },
        // A camera that reduces saturation and then applies a warm or cool
        // white balance. Absolute channel order alone can misidentify a rim.
        cast(s, marks, i) {
            for (const m of marks) {
                m.balance = i % 2 ? [0.90, 1, 1.15] : [1.13, 1, 0.91];
                m.saturation = 0.14 + 0.02 * Math.floor(i / 2);
            }
        },
        // Directional ambient light can raise the black level, while the
        // dark band still has over 45 levels of contrast against the sample.
        washout(s, marks, i) {
            for (const m of marks) Object.assign(m, {
                black: 100 + 2 * i, contrast: 0.50, saturation: 0.48
            });
            s.defocus = 1;
        },
        sleeve(s, marks, i) { marks[i % 2].fault = 'sleeve'; },
        highNoise(s, marks) {
            for (const m of marks) m.pwm = 7;
            s.noise = 19;
        },
        tilt(s, marks, i) {
            for (const m of marks) Object.assign(m, {
                size: 90, aspect: 0.73, skew: 0.09,
                pan: 0.35 + i * 0.02, tilt: m.role ? 0.17 : -0.17
            });
        }
    };
    const negatives = {
        wallpaper(s) { s.marks = []; s.clutter = true; },
        absent(s, marks, i) { s.marks = [marks[i % 2]]; },
        cropped(s, marks, i) { marks[i % 2].x = 9; },
        duplicate(s, marks, i) {
            marks.push({ ...marks[i % 2], x: s.width / 2, y: s.height / 2, size: 58 });
        },
        // A third screen that is dimmer than the first two should still
        // cause a refusal. Ensure the fast path does not hide a second pair.
        dimDuplicate(s, marks, i) {
            marks.push({ ...marks[i % 2], x: s.width / 2, y: s.height / 2,
                size: 66, contrast: 0.46, saturation: 0.17 });
        },
        sameRole(s, marks, i) { marks[0].role = marks[1].role = i % 2; },
        clipped(s, marks, i) { marks[i % 2].gray = flat(i % 2 ? 252 : 21); },
        mismatch(s, marks) { marks[0].gray = flat(203); },
        noColor(s, marks) { for (const m of marks) m.saturation = 0; }
    };
    for (const fault of ['round', 'solid', 'card', 'no-edge', 'glare', 'hotspot', 'shade'])
        negatives[fault] = (s, marks, i) => { marks[i % 2].fault = fault; };
    // Large scenes are an independent smoke suite, not extra votes added to
    // the main sample. Every group gets both camera orientations.
    const fullSizeGroups = ['rotation', 'mixed', 'perspective', 'cast', 'glare', 'dimDuplicate'];
    for (const [groups, count, valid] of [[positives, 6, true], [negatives, 4, false]]) {
        for (const [group, configure] of Object.entries(groups)) {
            if (large && !fullSizeGroups.includes(group)) continue;
            for (let i = 0; i < (large ? 2 : count); i++)
                yield scene(group, i, valid, configure, seedOffset, large);
        }
    }
}

// A close phone photo of a large HDMI monitor and a smaller laptop. The
// monitor is seen at an angle, and the shutter resolves the panel scan.
// Keep these full-size regression cases separate from the baseline corpus.
function* cameraScenes(seedOffset = 0) {
    // The same gradual light falloff on a close-up and a smaller view.
    // A specular highlight at the same location must still be rejected.
    for (const size of [380, 760]) {
        for (const fault of ['falloff', 'glare']) {
            yield scene('closeLight', size + Number(fault === 'glare'), fault === 'falloff', (s, marks) => {
                Object.assign(s, { width: 1920, height: 1440, noise: 2 });
                Object.assign(marks[0], { x: 1590, y: 890, angle: -0.025, size: 478, aspect: 1 });
                Object.assign(marks[1], { x: 454, y: 594, angle: 0.03, size, aspect: 1, fault });
            }, seedOffset, false);
        }
    }
    for (const fault of ['', 'duplicate', 'glare', 'hotspot', 'shade', 'rough']) {
        for (const [index, pwm] of [19, 23].entries()) {
            const s = scene('rotation', 0, !fault, (s, marks) => {
                Object.assign(s, { width: 1880, height: 1120, noise: 5 });
                Object.assign(marks[0], {
                    x: 1450, y: 610, size: 195, gray: [161, 148, 205],
                    aspect: 1, angle: 0, tilt: 0.1, pwm
                });
                Object.assign(marks[1], {
                    x: 600, y: 540, size: 810, gray: [151, 182, 194],
                    aspect: 1, angle: 0, tilt: 0.1, pan: index ? 0.12 : 0.32, pwm
                });
                if (fault === 'duplicate')
                    marks.push({ ...marks[index], x: 1530, y: 260, size: 76, pwm: 0 });
                else if (fault === 'rough') marks[index].pwm = 48;
                else marks[index].fault = fault;
            }, seedOffset, false);
            s.group = fault || 'pair';
            s.name = s.group + '/' + pwm;
            yield s;
        }
    }
    // Full-window display mode. The wider target fills 75-83% of the shot
    // height while both coloured outlines must still fit inside the photo.
    for (const variant of [0, 1]) {
        yield scene('fullWindow', variant, true, (s, marks) => {
            Object.assign(s, { width: 1920, height: 1080, noise: 6 });
            Object.assign(marks[0], {
                x: 1480, y: 565, size: variant ? 730 : 448,
                aspect: 0.94, angle: -0.035, tilt: -0.08, pan: -0.08, pwm: 17
            });
            Object.assign(marks[1], {
                x: 555, y: 540, size: variant ? 810 : 900,
                aspect: 0.96, angle: 0.03, tilt: 0.04, pan: 0.11, pwm: 20
            });
        }, seedOffset, false);
    }
}

module.exports = { render, scenes, cameraScenes };
