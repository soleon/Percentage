// Run with: node --test
import assert from 'node:assert/strict';
import { DatabaseSync } from 'node:sqlite';
import { beforeEach, test } from 'node:test';
import worker from './worker.js';

const GDI_ERROR = `System.Runtime.InteropServices.ExternalException (0x80004005): A generic error occurred in GDI+.
   at System.Drawing.Bitmap.GetHicon()
   at Percentage.App.Extensions.NotifyIconExtensions.<>c__DisplayClass2_0.<SetIcon>b__0(Object state) in App\\Extensions\\NotifyIconExtensions.cs:line 90
   at System.Windows.Threading.DispatcherOperation.Invoke()`;

const REPORT = {
    version: '2.3.0+8c63d27e31a5dc78b7e84f72ca805c02d0b714a2',
    flavour: 'store',
    arch: 'win-x64',
    os: 'Microsoft Windows 10.0.26100',
    runtime: '.NET 10.0.1',
    language: 'de',
    error: GDI_ERROR
};

let env, calls, githubStatus;

// The parts of Cloudflare's D1 that the worker uses, on a real SQLite database.
function createDatabase() {
    const db = new DatabaseSync(':memory:');
    const prepare = (sql, values = []) => ({
        bind: (...bound) => prepare(sql, bound),
        all: () => ({ results: db.prepare(sql).all(...values) }),
        first: async () => db.prepare(sql).get(...values),
        run: async () => db.prepare(sql).run(...values)
    });
    return { prepare, batch: async statements => statements.map(statement => statement.all()) };
}

beforeEach(() => {
    calls = [];
    githubStatus = 201;
    env = {
        DB: createDatabase(),
        GITHUB_TOKEN: 'test',
        RATE_LIMITER: { limit: async () => ({ success: true }) },
        REPOSITORY: 'owner/repo'
    };
    globalThis.fetch = async (url, { body }) => {
        calls.push({ path: new URL(url).pathname, ...JSON.parse(body) });
        return Response.json({ number: 40 + calls.length }, { status: githubStatus });
    };
});

const send = async (changes, method = 'POST') => (await worker.fetch(new Request('https://service.test/', {
    method,
    body: method === 'POST' ? JSON.stringify({ ...REPORT, ...changes }) : undefined
}), env)).status;

const sendFeedback = async (feedback, details) => (await worker.fetch(new Request('https://service.test/', {
    method: 'POST',
    body: JSON.stringify({ feedback, details })
}), env)).status;

test('files the first report as an issue with all details', async () => {
    assert.equal(await send(), 202);
    assert.equal(calls.length, 1);
    assert.equal(calls[0].path, '/repos/owner/repo/issues');
    assert.equal(calls[0].title,
        'ExternalException in Percentage.App.Extensions.NotifyIconExtensions.<>c__DisplayClass2_0.<SetIcon>b__0');
    for (const value of Object.values(REPORT)) assert.ok(calls[0].body.includes(value));
});

test('adds reports 2, 4 and 8 of the same error as comments', async () => {
    for (let i = 0; i < 9; i++) assert.equal(await send(), 202);
    assert.deepEqual(calls.map(call => call.path),
        ['/repos/owner/repo/issues', ...Array(3).fill('/repos/owner/repo/issues/41/comments')]);
    assert.match(calls.at(-1).body, /^Report 8 /);
});

test('comments on the same issue when a new version has the error', async () => {
    await send();
    await send({ version: '2.4.0' });
    assert.equal(calls[1].path, '/repos/owner/repo/issues/41/comments');
    assert.match(calls[1].body, /version: 2\.4\.0/);
});

test('files a different error as a new issue', async () => {
    await send();
    await send({ error: 'System.IO.IOException: x\n   at A.B.C()' });
    assert.deepEqual(calls.map(call => call.title === undefined), [false, false]);
});

test('tries again after GitHub fails', async () => {
    githubStatus = 500;
    assert.equal(await send(), 502);
    githubStatus = 201;
    assert.equal(await send(), 202);
    assert.equal(calls[1].path, '/repos/owner/repo/issues');
    await send();
    assert.equal(calls[2].path, '/repos/owner/repo/issues/42/comments');
});

test('stops new errors at the daily limit but still counts known ones', async () => {
    for (let i = 0; i < 100; i++) assert.equal(await send({ error: `System.Exception: x\n   at A.${'B'.repeat(i + 1)}()` }), 202);
    assert.equal(await send(), 429);
    assert.equal(await send({ error: 'System.Exception: x\n   at A.B()' }), 202);
});

test('rejects anything that is not a report', async () => {
    assert.equal(await send({}, 'GET'), 405);
    for (const bad of [
        { version: 'x' }, { version: undefined }, { flavour: 'other' }, { os: '@someone' }, { language: '' },
        { language: undefined }, { version: 2.2 }, { version: ['2.2.2'] },
        { error: 'Buy now' }, { error: 5 }, { error: undefined }, { error: GDI_ERROR + 'x'.repeat(60_000) }
    ]) {
        assert.equal(await send(bad), 400, JSON.stringify(bad).slice(0, 80));
    }
    const invalid = new Request('https://service.test/', { method: 'POST', body: 'null' });
    assert.equal((await worker.fetch(invalid, env)).status, 400);
    assert.equal(calls.length, 0);
});

test('files feedback with and without details', async () => {
    const { error, ...details } = REPORT;
    assert.equal(await sendFeedback('\r\nPlease add a dark icon \u{1F600}\r\nThanks', details), 202);
    assert.equal(calls[0].path, '/repos/owner/repo/issues');
    assert.equal(calls[0].title, 'Feedback: Please add a dark icon \u{1F600}');
    for (const value of ['Thanks', ...Object.values(details)]) assert.ok(calls[0].body.includes(value));

    assert.equal(await sendFeedback(`${'\u{1F600}'.repeat(200)} \`\`\` @someone`, null), 202);
    assert.equal(calls[1].title, `Feedback: ${'\u{1F600}'.repeat(100)}`);
    assert.equal(calls[1].body.split('```').length, 3);
    assert.match(calls[1].body, /^Report 1 without details\n\n```\n/);
});

test('adds the same feedback again as a comment', async () => {
    for (let i = 0; i < 2; i++) assert.equal(await sendFeedback('Nice app', null), 202);
    assert.deepEqual(calls.map(call => call.path),
        ['/repos/owner/repo/issues', '/repos/owner/repo/issues/41/comments']);
});

test('rejects anything that is not feedback', async () => {
    const { error, ...details } = REPORT;
    for (const [feedback, extra] of [
        ['', null], [' \r\n', null], [5, null], [null, null], ['x'.repeat(5_001), null],
        ['Nice app', undefined], ['Nice app', 'win-x64'], ['Nice app', {}], ['Nice app', { ...details, os: '@someone' }]
    ]) {
        assert.equal(await sendFeedback(feedback, extra), 400, JSON.stringify([feedback, extra]).slice(0, 80));
    }
    assert.equal(calls.length, 0);
});

test('rejects a sender over the rate limit', async () => {
    env.RATE_LIMITER.limit = async () => ({ success: false });
    assert.equal(await send(), 429);
    assert.equal(calls.length, 0);
});

test('keeps the error inside its code block', async () => {
    await send({ error: `${GDI_ERROR}\n\`\`\`\n@someone` });
    assert.equal(calls[0].body.split('```').length, 3);
    assert.ok(calls[0].body.endsWith('\n```'));
});

test('groups by type and place, not by message, line or lambda number', async () => {
    await send();
    await send({
        error: GDI_ERROR
            .replace('A generic error occurred in GDI+.', 'Allgemeiner Fehler in GDI+.')
            .replace(':line 90', ':line 95')
            .replace('DisplayClass2_0', 'DisplayClass7_0')
            .replace('b__0', 'b__3')
    });
    await send({ error: GDI_ERROR.replace('0x80004005', '0x80070005') });
    assert.deepEqual(calls.map(call => call.path), ['/repos/owner/repo/issues',
        '/repos/owner/repo/issues/41/comments', '/repos/owner/repo/issues']);
});

test('groups by the inner exception too, with Windows line ends', async () => {
    const error = [
        'System.Configuration.ConfigurationErrorsException: Failed to save settings: Unable to save config.',
        ' ---> System.UnauthorizedAccessException: Zugriff verweigert',
        '   at System.IO.File.Move(String a, String b)',
        '   --- End of inner exception stack trace ---',
        '   at Percentage.App.Properties.Settings.Save() in App\\Properties\\Settings.cs:line 20'
    ].join('\r\n');
    await send({ error });
    await send({ error: error.replace('UnauthorizedAccessException', 'IO.IOException') });
    assert.deepEqual(calls.map(call => call.title),
        Array(2).fill('ConfigurationErrorsException in Percentage.App.Properties.Settings.Save'));
});
