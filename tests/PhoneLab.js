'use strict';

// Offline detection lab, Node 18+. No camera, browser, server, or saved photos.
//   node tests/PhoneLab.js                        # working tree, no Git needed
//   node tests/PhoneLab.js --compare --details    # add v1.6.0 from the local tag
//   node tests/PhoneLab.js --group perspective    # one scene family
//   node tests/PhoneLab.js --strict               # fail on any incorrect result
//   node tests/PhoneLab.js --large                # 12 scenes at 1920 x 1152 or portrait
//   node tests/PhoneLab.js --camera               # close HDMI + laptop under scan lines
//   node tests/PhoneLab.js --seed 23              # vary camera pose, scale and noise
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { execFileSync } = require('node:child_process');
const { performance } = require('node:perf_hooks');
const { createHash } = require('node:crypto');
const { render, scenes, cameraScenes } = require('./PhoneLabScenes');
const root = path.resolve(__dirname, '..');
const page = 'src/UI/PhoneMatch.html';

// Most faults alternate between the two screens. The camera pairs use
// scan amplitudes 19 and 23 as their IDs instead of zero-based indices.
function affectedRole(scene) {
    const index = Number(scene.name.split('/')[1]);
    if (index === 19 || index === 23) return index === 19 ? 0 : 1;
    return index % 2;
}

function expectedRoles(scene) {
    switch (scene.group) {
        case 'wallpaper': return [];
        case 'absent': return [affectedRole(scene)];
        case 'sameRole': return [affectedRole(scene), affectedRole(scene)];
        case 'duplicate': case 'dimDuplicate': return [0, 1, affectedRole(scene)];
        default: return [0, 1];
    }
}

// Keep the contract independent of the generator. Counting its own output
// would let a deleted family, duplicate ID or relabelled negative pass CI.
function checkScenes(cases, { camera, large, group } = {}) {
    const pending = new Map();
    function need(family, index, accepted, width, height) {
        if (!group || family === group)
            pending.set(family + '/' + index, { family, accepted, width, height });
    }
    if (camera) {
        for (const size of [380, 760]) {
            need('closeLight', size, true, 1920, 1440);
            need('closeLight', size + 1, false, 1920, 1440);
        }
        for (const family of ['pair', 'duplicate', 'glare', 'hotspot', 'shade', 'rough'])
            for (const pwm of [19, 23]) need(family, pwm, family === 'pair', 1880, 1120);
        for (const index of [0, 1]) need('fullWindow', index, true, 1920, 1080);
    } else {
        const usable = large ? ['rotation', 'mixed', 'perspective', 'cast'] :
            ['rotation', 'perspective', 'distant', 'defocus', 'dim', 'lifted', 'whiteBalance', 'pwm',
                'clutter', 'dropout', 'mixed', 'cast', 'washout', 'sleeve', 'highNoise', 'tilt'];
        const rejected = large ? ['glare', 'dimDuplicate'] :
            ['wallpaper', 'absent', 'cropped', 'duplicate', 'dimDuplicate', 'sameRole', 'clipped', 'mismatch',
                'noColor', 'round', 'solid', 'card', 'no-edge', 'glare', 'hotspot', 'shade'];
        for (const family of [...usable, ...rejected]) {
            const accepted = usable.includes(family);
            const scale = large ? 4 : 1;
            for (let i = 0; i < (large ? 2 : accepted ? 6 : 4); i++) {
                const portrait = i % 3 === 1;
                need(family, i, accepted, (portrait ? 288 : 480) * scale, (portrait ? 480 : 288) * scale);
            }
        }
    }
    if (!pending.size) throw new Error('No matching scenes');
    let pairs = 0;
    for (const scene of cases) {
        const expected = pending.get(scene.name);
        if (!expected) throw new Error('Unexpected or duplicate scene: ' + scene.name);
        if (scene.group !== expected.family || scene.accepted !== expected.accepted ||
            scene.width !== expected.width || scene.height !== expected.height)
            throw new Error('Wrong group, class or dimensions: ' + scene.name);
        const roles = expectedRoles(scene);
        if (!Array.isArray(scene.marks) || scene.marks.length !== roles.length ||
            !roles.every((role, i) => {
                const m = scene.marks[i];
                return m && m.role === role && Number.isFinite(m.size) && m.size > 0 &&
                    Number.isFinite(m.x) && m.x >= 0 && m.x < scene.width &&
                    Number.isFinite(m.y) && m.y >= 0 && m.y < scene.height &&
                    Array.isArray(m.center) && m.center.length === 3 &&
                    [0, 1, 2].every(c => Number.isInteger(m.center[c]) && m.center[c] >= 0 && m.center[c] <= 255);
            })) throw new Error('Wrong targets: ' + scene.name);
        pending.delete(scene.name);
        if (scene.accepted) pairs++;
    }
    if (pending.size) throw new Error('Missing scenes: ' + [...pending.keys()].join(', '));
    return { pairs, controls: cases.length - pairs };
}

function checkPixels(scene, { width, height, pixels }, seen) {
    if (width !== scene.width || height !== scene.height || !(pixels instanceof Uint8ClampedArray) ||
        pixels.length !== width * height * 4)
        throw new Error('Wrong RGBA size: ' + scene.name);
    let varied = false;
    for (let i = 0; i < pixels.length; i += 4) {
        if (pixels[i + 3] !== 255) throw new Error('Unexpected transparency: ' + scene.name);
        if (pixels[i] !== pixels[0] || pixels[i + 1] !== pixels[1] || pixels[i + 2] !== pixels[2]) varied = true;
    }
    if (!varied) throw new Error('Blank scene: ' + scene.name);
    // Two same-colour frames alone can also yield "ambiguous". Verify all
    // three centres actually reached the image, even for the dim duplicate.
    // Nine rows average one scan-line cycle on the larger camera targets.
    if (scene.group === 'duplicate' || scene.group === 'dimDuplicate') {
        for (const mark of scene.marks) {
            const x = Math.floor(mark.x), y = Math.floor(mark.y), sum = [0, 0, 0];
            if (x < 4 || y < 4 || x + 4 >= width || y + 4 >= height)
                throw new Error('Cropped target: ' + scene.name);
            for (let j = y - 4; j <= y + 4; j++)
                for (let i = x - 4; i <= x + 4; i++)
                    for (let c = 0; c < 3; c++) sum[c] += pixels[(j * width + i) * 4 + c];
            if (sum.some((value, c) => Math.abs(value / 81 - mark.center[c]) > 5))
                throw new Error('Missing rendered target: ' + scene.name);
        }
    }
    const key = createHash('sha256').update(pixels).digest('hex');
    if (seen.has(key)) throw new Error('Duplicate image: ' + scene.name + ' and ' + seen.get(key));
    seen.set(key, scene.name);
}

// Run the page's own detector. File decoding, rendering and transport are
// intentionally outside this lab. We feed identical RGBA values to each build.
function detector(html) {
    const element = () => ({ dataset: {}, style: {}, classList: { toggle() {} }, setAttribute() {} });
    const ui = Object.fromEntries(Array.from(html.matchAll(/\bid="([^"]+)"/g), m => [m[1], element()]));
    let source;
    ui.photo.getContext = () => ({
        getImageData(x, y, width, height) {
            const data = new Uint8ClampedArray(width * height * 4);
            for (let i = 0; i < height; i++) {
                const start = ((y + i) * source.width + x) * 4;
                data.set(source.pixels.subarray(start, start + width * 4), i * width * 4);
            }
            return { data, width, height };
        }
    });
    // Native globals (Node 20.18+) keep per-pixel Math calls in the same
    // realm. Older Node also works, but proxied globals slow down this lab.
    const context = vm.createContext(vm.constants?.DONT_CONTEXTIFY);
    Object.assign(context, {
        document: { documentElement: {}, getElementById: id => ui[id], querySelectorAll: () => [] },
        window: { addEventListener() {} }, navigator: { language: 'en' },
        location: { hash: '', pathname: '/' }, history: { replaceState() {} }
    });
    const code = html.match(/<script>([\s\S]*?)<\/script>/i)[1];
    new vm.Script(code, { filename: page }).runInContext(context);
    const detect = new vm.Script('points = []; ({ reason: frames(), points })');
    return input => {
        source = input;
        ui.photo.width = input.width;
        ui.photo.height = input.height;
        return detect.runInContext(context);
    };
}

// A control has to reach the intended rejection path. A noisy background
// returning "neither" cannot substitute for a third screen or a reflection.
function correctRejection(scene, reason, count) {
    switch (scene.group) {
        case 'duplicate': case 'dimDuplicate': case 'sameRole':
            return reason === 'ambiguous' && count === 0;
        case 'wallpaper': case 'noColor':
            return reason === 'neither' && count === 0;
        case 'round':
            return reason === 'shape' && count === 0;
        case 'absent':
            return reason === (affectedRole(scene) ? 'noReference' : 'noTarget') && count === 0;
        case 'cropped': case 'solid': case 'card': case 'no-edge':
            return reason === (affectedRole(scene) ? 'noTarget' : 'noReference') && count === 0;
        case 'clipped':
            return reason === 'dark' && count === affectedRole(scene);
        case 'mismatch':
            return reason === 'mismatch' && count === 1;
        case 'closeLight': case 'glare': case 'hotspot': case 'shade': case 'rough':
            return (reason === 'uneven' || reason === 'dark') && count === affectedRole(scene);
        default: return false;
    }
}

function score(scene, { reason, points }, strict = false) {
    if (typeof reason !== 'string' || !Array.isArray(points)) return { status: 'invalid' };
    // A failed second sample may leave the first point. Never accept a
    // complete pair, a stale-file response or an unknown error as a control.
    if (strict && !scene.accepted && reason && !correctRejection(scene, reason, points.length))
        return { status: 'invalid', reason };
    if (!scene.accepted) return reason ? { status: 'correct' } : { status: 'falseAccept' };
    if (reason) return { status: 'miss', reason };
    if (points.length !== 2) return { status: 'invalid' };
    let maxError = 0;
    for (let i = 0; i < 2; i++) {
        const p = points[i], m = scene.marks[i];
        const distance = mark => Math.hypot(p.x + 0.5 - mark.x, p.y + 0.5 - mark.y);
        if (distance(scene.marks[1 - i]) < distance(m)) return { status: 'wrongOrder' };
        if (!Number.isFinite(p.x + p.y) || distance(m) > m.size * 0.15)
            return { status: 'wrongPosition' };
        if (!Array.isArray(p.rgb) || p.rgb.length !== 3 || !p.rgb.every(Number.isInteger))
            return { status: 'invalid' };
        for (let c = 0; c < 3; c++) maxError = Math.max(maxError, Math.abs(p.rgb[c] - m.center[c]));
    }
    return { status: maxError <= 4 ? 'correct' : 'wrongRGB', maxError };
}

function report(name, results, details) {
    const positives = results.filter(r => r.accepted);
    const negatives = results.filter(r => !r.accepted);
    const count = (data, code) => data.filter(r => r.status === code).length;
    const times = results.map(r => r.elapsed).sort((a, b) => a - b);
    const quantile = fraction => times[Math.ceil(fraction * times.length) - 1].toFixed(1);
    const errors = results.filter(r => r.status !== 'correct');
    const maxError = Math.max(0, ...results.map(r => r.maxError || 0));
    console.log(name, {
        measuredCorrectly: count(positives, 'correct') + '/' + positives.length,
        misses: count(results, 'miss'), wrongRGB: count(results, 'wrongRGB'), maxChannelError: maxError,
        wrongPosition: count(results, 'wrongPosition'), wrongOrder: count(results, 'wrongOrder'),
        falseAccepts: count(negatives, 'falseAccept') + '/' + negatives.length,
        invalid: count(results, 'invalid'),
        detectorMs: { median: quantile(0.5), p95: quantile(0.95) }
    });
    if (details) for (const r of errors)
        console.log(' ', r.name, r.status, r.reason || r.maxError || '');
    return errors.length;
}

function main(args) {
    const options = new Set(['--compare', '--details', '--strict', '--large', '--camera']);
    let group, seed = 0;
    for (let i = 0; i < args.length; i++) {
        if (args[i] === '--seed') {
            seed = Number(args[++i]);
            if (!Number.isInteger(seed) || seed < 0 || seed > 0xffffffff)
                throw new Error('Use an unsigned 32-bit integer for --seed');
        } else if (args[i] === '--group') {
            group = args[++i];
            if (!group || group.startsWith('-')) throw new Error('Missing --group name');
        } else if (!options.has(args[i])) throw new Error('Unknown option ' + args[i]);
    }
    const large = args.includes('--large'), camera = args.includes('--camera');
    const strict = args.includes('--strict');
    if (large && camera) throw new Error('Run --large and --camera separately.');
    console.log(camera ? 'Phone camera regressions' : large ? 'Full-size smoke suite' : 'Detection lab',
        { seed, group: group || 'all' });
    const builds = [];
    if (args.includes('--compare')) {
        const tag = execFileSync('git', ['show', 'v1.6.0:' + page], { cwd: root, encoding: 'utf8' });
        builds.push({ name: 'v1.6.0', detect: detector(tag), results: [] });
    }
    builds.push({ name: 'current', detect: detector(fs.readFileSync(path.join(root, page), 'utf8')), results: [] });
    const cases = [...(camera ? cameraScenes(seed) : scenes(seed, large))]
        .filter(scene => !group || group === scene.group);
    if (!cases.length) throw new Error('No matching scenes');
    const plan = strict && checkScenes(cases, { camera, large, group });
    const seen = new Map();
    for (const scene of cases) {
        const input = render(scene);
        if (strict) checkPixels(scene, input, seen);
        for (const build of builds) {
            const before = performance.now();
            const measured = build.detect(input);
            const elapsed = performance.now() - before;
            build.results.push({ name: scene.name, accepted: scene.accepted, elapsed,
                ...score(scene, measured, strict && build.name === 'current') });
        }
    }
    for (const build of builds) {
        if (build.results.length !== cases.length) throw new Error('Incomplete results: ' + build.name);
        const errors = report(build.name, build.results, args.includes('--details'));
        if (build.name === 'current' && strict) {
            console.log('Strict ' + (camera ? 'camera' : large ? 'large' : 'default') +
                ': ' + cases.length + ' scenes, ' + plan.pairs + ' usable, ' + plan.controls +
                ' negative, ' + errors + ' errors, seed ' + seed + (group ? ', group ' + group : '') + '.');
            if (errors) process.exitCode = 1;
        }
    }
}
module.exports = { checkScenes, checkPixels, score };
if (require.main === module) main(process.argv.slice(2));
