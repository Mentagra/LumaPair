'use strict';

// Run the page fixtures with Node's actual test runner. Its normal success
// status permits skipped tests, todo tests and even an empty test file.
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const { inspect } = require('node:util');

// The child imports this same module as a reporter. Keep diagnostics on
// stderr and return a single structured document, independent of TAP layout.
async function* reporter(events) {
    const result = { passed: [], plans: [], summaries: [] };
    for await (const { type, data } of events) {
        if (type === 'test:stdout' || type === 'test:stderr') process.stderr.write(data.message);
        if (type === 'test:fail') {
            process.stderr.write('Failed: ' + data.name + '\n' + inspect(data.details.error, { depth: 8 }) + '\n');
        }
        if (type === 'test:pass') {
            if (data.skip || data.todo) process.stderr.write('Skipped or todo: ' + data.name + '\n');
            else if (data.nesting === 0 && data.details.type === 'test') result.passed.push(data.name);
        }
        if (type === 'test:plan' && data.nesting === 0) result.plans.push(data.count);
        if (type === 'test:summary' && !data.file) result.summaries.push(data);
    }
    yield JSON.stringify(result);
}

function verify({ passed, plans, summaries }, required, label = 'Phone page') {
    assert.equal(summaries.length, 1, 'Expected a complete Node test summary');
    const { success, counts } = summaries[0];
    assert.equal(success, true, 'Phone tests did not complete successfully');
    for (const key of ['failed', 'skipped', 'cancelled', 'todo'])
        assert.equal(counts[key], 0, 'Unexpected phone test count for ' + key);
    assert.equal(counts.tests, counts.passed, 'Every registered test must pass');
    assert.ok(counts.tests >= counts.topLevel, 'More top-level tests than total registrations');
    assert.deepEqual(plans, [passed.length], 'Top-level plan differs from the completed fixtures');
    assert.equal(counts.topLevel, passed.length, 'Incomplete top-level fixture list');
    assert.equal(new Set(passed).size, passed.length, 'Duplicate phone test name');
    // This committed baseline is independent of the file under test. Merely
    // replacing a deleted test with another one cannot satisfy the contract.
    assert.ok(Array.isArray(required) && required.length > 0, 'Missing phone test plan');
    assert.equal(new Set(required).size, required.length, 'Duplicate entry in the test plan');
    for (const name of required) assert.ok(passed.includes(name), 'Missing test: ' + name);
    return label + ': ' + passed.length + ' fixtures passed, 0 skipped/todo.';
}

function run(file, required, label) {
    const child = spawnSync(process.execPath, ['--test', '--test-reporter=' + pathToFileURL(__filename).href,
        'tests/' + file], {
        cwd: path.resolve(__dirname, '..'), encoding: 'utf8', windowsHide: true,
        timeout: 300000, maxBuffer: 8 * 1024 * 1024
    });
    if (child.stderr) process.stderr.write(child.stderr);
    if (child.error) throw child.error;
    if (child.status !== 0) throw new Error('Phone page tests exited with ' + (child.signal || child.status));
    console.log(verify(JSON.parse(child.stdout), required, label));
}

module.exports = reporter;
module.exports.verify = verify;
if (require.main === module) {
    const plan = require('./PhonePlan.json');
    assert.ok(plan.page.length >= 65 && plan.checks.length >= 5, 'Incomplete phone suite baseline');
    run('PhonePageTests.js', plan.page, 'Phone page');
    run('PhoneSuiteTests.js', plan.checks, 'Phone contracts');
}
