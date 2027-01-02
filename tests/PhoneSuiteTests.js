'use strict';

// Contract checks use synthetic summaries, scene metadata and offline pixels.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { verify: verifySuite } = require('./PhoneSuite');
const { checkScenes, checkPixels, score } = require('./PhoneLab');
const { scenes, cameraScenes, render } = require('./PhoneLabScenes');

const names = [
    ...Array.from({ length: 41 }, (_, i) => 'case ' + i),
    ...Array.from({ length: 6 }, (_, i) => 'numbered portrait preserves RGB through ' + i),
    ...Array.from({ length: 5 }, (_, i) => 'automatic selection handles ' + i),
    ...['ru-RU', 'en-US'].flatMap(lang => Array.from({ length: 5 }, (_, i) => 'flow ' + i + ' in ' + lang)),
    ...['retryref', 'retrytarget'].map(phase => phase + ' keeps only the requested counterpart')
];

function report(passed = names) {
    const counts = { failed: 0, skipped: 0, cancelled: 0, todo: 0, topLevel: passed.length,
        tests: passed.length, passed: passed.length };
    return { passed, plans: [passed.length], summaries: [{ counts, success: true }] };
}

const verify = result => verifySuite(result, names);

test('a growing page suite is allowed, missing or repeated coverage is not', () => {
    assert.match(verify(report([...names, 'new case'])), /65 fixtures/);
    assert.throws(() => verify(report([])));
    assert.throws(() => verify(report(names.slice(1))));
    assert.throws(() => verify(report([...names, names[0]])), /Duplicate/);
    assert.throws(() => verify(report(['unrelated case', ...names.slice(1)])), /Missing test/);
    assert.throws(() => verifySuite(report(), []), /Missing phone test plan/);
    assert.throws(() => verifySuite(report(), [...names,names[0]]), /Duplicate entry/);
    for (const prefix of ['numbered portrait', 'automatic selection', 'flow 1 in ru-RU', 'retrytarget']) {
        const changed = names.map(name => name.startsWith(prefix) ? 'other ' + name : name);
        assert.throws(() => verify(report(changed)));
    }
});

test('an incomplete plan, skip, todo, failure or cancellation fails the job', () => {
    for (const field of ['skipped', 'todo', 'failed', 'cancelled']) {
        const result = report();
        result.summaries[0].counts[field]++;
        assert.throws(() => verify(result), new RegExp(field));
    }
    assert.throws(() => verify({ ...report(), summaries: [] }));
    assert.throws(() => verify({ ...report(), plans: [65] }));
    const partial = report();
    partial.summaries[0].counts.passed--;
    assert.throws(() => verify(partial));
    partial.summaries[0].counts.passed = partial.summaries[0].counts.tests = 0;
    assert.throws(() => verify(partial));
});

test('strict lab contracts reject missing, duplicated, relabelled and resized cases', () => {
    for (const [input, options, pairs, controls] of [
        [[...scenes(23)], {}, 96, 64],
        [[...scenes(0, true)], { large: true }, 8, 4],
        [[...cameraScenes()], { camera: true }, 6, 12],
        [[...cameraScenes()].filter(s => s.group === 'closeLight'), { camera: true, group: 'closeLight' }, 2, 2]
    ]) {
        assert.deepEqual(checkScenes(input, options), { pairs, controls });
        const [first, ...rest] = input;
        assert.throws(() => checkScenes(rest, options), /Missing/);
        assert.throws(() => checkScenes([rest[0], ...rest], options), /duplicate/);
        assert.throws(() => checkScenes([{ ...first, accepted: !first.accepted }, ...rest], options), /class/);
        assert.throws(() => checkScenes([{ ...first, width: 1 }, ...rest], options), /dimensions/);
        assert.throws(() => checkScenes([{ ...first, marks: [] }, ...rest], options), /targets/);
        assert.throws(() => checkScenes([{ ...first, marks: [...first.marks].reverse() }, ...rest], options), /targets/);
        const triple = input.find(s => s.group === 'duplicate' || s.group === 'dimDuplicate');
        if (triple) {
            const replace = marks => input.map(s => s === triple ? { ...s, marks } : s);
            const [a, b, c] = triple.marks;
            assert.throws(() => checkScenes(replace([a, b]), options), /targets/);
            assert.throws(() => checkScenes(replace([a, b, { ...c, role: 1 - c.role }]), options), /targets/);
        }
    }
});

test('strict controls must contain complete and distinct rendered images', () => {
    const scene = { width: 2, height: 1, name: 'control' };
    const seen = new Map();
    const check = pixels => checkPixels(scene, { ...scene, pixels: new Uint8ClampedArray(pixels) }, seen);
    assert.throws(() => check([]), /RGBA size/);
    assert.throws(() => check(8), /transparency/);
    assert.throws(() => check([0,0,0,255,0,0,0,255]), /Blank/);
    check([0,0,0,255,1,2,3,255]);
    assert.throws(() => check([0,0,0,255,1,2,3,255]), /Duplicate image/);

    // A renderer can silently omit targets while leaving a fully opaque,
    // unique and nonuniform image. The original metadata must still apply.
    for (const group of ['duplicate', 'dimDuplicate']) {
        const triple = [...scenes()].find(s => s.group === group);
        const [a, b, c] = triple.marks;
        checkPixels(triple, render(triple), new Map());
        for (const marks of [[c], [a, c], [a, b]]) {
            const image = render({ ...triple, marks });
            assert.throws(() => checkPixels(triple, image, new Map()), /Missing rendered target/);
        }
    }
});

test('only a real detector refusal can satisfy a strict negative control', () => {
    const negative = { accepted: false, group: 'glare', name: 'glare/1' };
    const result = (reason, points) => score(negative, { reason, points }, true).status;
    assert.equal(result('uneven', [{}]), 'correct');
    assert.equal(result('', []), 'falseAccept');
    assert.equal(result('noTarget', [{}, {}]), 'invalid');
    assert.equal(result('unexpected', []), 'invalid');
    assert.equal(result('uneven', []), 'invalid');
    assert.equal(result('neither', []), 'invalid');
    for (const s of [...scenes(), ...scenes(0, true), ...cameraScenes()].filter(s => !s.accepted)) {
        const ambiguous = ['duplicate', 'dimDuplicate', 'sameRole'].includes(s.group);
        const measurement = { reason: 'ambiguous', points: [] };
        assert.equal(score(s, measurement, true).status, ambiguous ? 'correct' : 'invalid', s.name);
        assert.equal(score(s, { ...measurement, points: [{}] }, true).status, 'invalid', s.name);
        if (ambiguous) {
            for (const reason of ['neither', 'noTarget', 'noReference', 'dark', 'uneven']) {
                assert.equal(score(s, { reason, points: [] }, true).status, 'invalid', s.name);
                assert.equal(score(s, { reason, points: [] }).status, 'correct', s.name);
            }
        }
    }
});
