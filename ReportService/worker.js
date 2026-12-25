// Turns error reports and feedback from the app into issues in a private GitHub repository. Setup: README.md.
// Everything in a request comes from strangers, so only fields that match these patterns get through.
const FIELDS = {
    version: /^\d{1,5}(\.\d{1,5}){1,3}(\+[0-9a-f]{7,40})?$/,
    flavour: /^(store|portable)$/,
    arch: /^[a-z0-9-]{1,20}$/,
    os: /^[\w. ]{1,60}$/,
    runtime: /^[\w. -]{1,60}$/,
    language: /^[\w-]{1,20}$/
};
const MAX_ERROR_LENGTH = 60_000; // A GitHub issue holds 65,536 characters.
const MAX_FEEDBACK_LENGTH = 5_000; // The text box in the app has the same limit.
// shortcut: one stranger can use up the day's new issues; count per sender if that happens.
const MAX_NEW_PER_DAY = 100;

export default {
    async fetch(request, env) {
        if (request.method !== 'POST') return status(405);

        const sender = request.headers.get('cf-connecting-ip') ?? '';
        if (!(await env.RATE_LIMITER.limit({ key: sender })).success) return status(429);

        const report = await request.json().catch(() => null);
        const isFeedback = report?.feedback !== undefined;
        const text = isFeedback ? report.feedback : report?.error;
        if (typeof text !== 'string' ||
            text.length > (isFeedback ? MAX_FEEDBACK_LENGTH : MAX_ERROR_LENGTH)) return status(400);

        // The user chooses whether the details go with the feedback.
        const details = isFeedback ? report.details : report;
        if (details !== null && !Object.entries(FIELDS).every(([name, pattern]) =>
            typeof details?.[name] === 'string' && pattern.test(details[name]))) return status(400);

        const signature = isFeedback ? getFeedbackSignature(text) : getSignature(text);
        if (!signature) return status(400);

        return status(await file(text, details, signature, env));
    }
};

async function file(text, details, { title, key }, env) {
    const fingerprint = await hash(key);
    const version = details?.version.split('+')[0] ?? '';
    const [, { results: [{ known, today }] }] = await env.DB.batch([
        env.DB.prepare(`CREATE TABLE IF NOT EXISTS reports (fingerprint TEXT, version TEXT, count INTEGER,
            issue INTEGER, created TEXT, PRIMARY KEY (fingerprint, version))`),
        env.DB.prepare(`SELECT EXISTS (SELECT 1 FROM reports WHERE fingerprint = ?1 AND version = ?2) AS known,
            (SELECT COUNT(*) FROM reports WHERE created = date('now')) AS today`).bind(fingerprint, version)
    ]);
    if (!known && today >= MAX_NEW_PER_DAY) return 429;

    const { count, issue } = await env.DB.prepare(`INSERT INTO reports VALUES (?1, ?2, 1,
            (SELECT MAX(issue) FROM reports WHERE fingerprint = ?1), date('now'))
        ON CONFLICT DO UPDATE SET count = count + 1 RETURNING count, issue`).bind(fingerprint, version).first();

    // Only report 1, 2, 4, 8, ... of each app version reaches GitHub, so a common error cannot flood it.
    if (count & (count - 1)) return 202;

    // shortcut: two first reports at the same moment open two issues; close one by hand.
    const body = format(text, details, count);
    const response = issue
        ? await github(env, `issues/${issue}/comments`, { body })
        : await github(env, 'issues', { title, body });
    if (!response.ok) {
        console.error('GitHub answered', response.status);
        // The next report then tries again.
        await env.DB.prepare('UPDATE reports SET count = count - 1 WHERE fingerprint = ?1 AND version = ?2')
            .bind(fingerprint, version).run();
        return 502;
    }

    if (!issue) {
        await env.DB.prepare('UPDATE reports SET issue = ?2 WHERE fingerprint = ?1')
            .bind(fingerprint, (await response.json()).number).run();
    }

    return 202;
}

// Groups by exception types and the first code locations. Messages depend on the Windows language.
function getSignature(error) {
    const types = [...error.matchAll(
        /^ *(?:-+> (?:\(Inner Exception #\d+\) )?)?((?:[A-Za-z_]\w*\.)+\w*(?:Exception|Error))(?: \((0x[0-9A-Fa-f]{8})\))?/gm)]
        .map(([, type, code]) => code ? `${type} ${code}` : type);
    const frames = [...error.matchAll(/^ *at ([^\s(]{1,300})\(/gm)].map(([, frame]) => frame);
    if (!types.length || !frames.length) return null;

    const type = types[0].split(' ')[0].split('.').at(-1);
    const place = frames.find(frame => frame.startsWith('Percentage.')) ?? frames[0];
    return {
        title: `${type} in ${place}`.slice(0, 200),
        // The compiler numbers lambdas, and those numbers change between versions.
        key: [...types, ...frames.slice(0, 5).map(frame => frame.replace(/\d+/g, ''))].join('\n')
    };
}

// The same text again, for example because the answer to the app got lost, goes to the same issue.
function getFeedbackSignature(feedback) {
    const text = feedback.trim();
    // By character, because half an emoji is not valid text.
    return text && { title: `Feedback: ${[...text.split(/[\r\n]/)[0]].slice(0, 100).join('')}`, key: `feedback\n${text}` };
}

function format(text, details, count) {
    const heading = details
        ? `Report ${count} from this version\n\n${Object.keys(FIELDS).map(name => `- ${name}: ${details[name]}`).join('\n')}`
        : `Report ${count} without details`;
    // Without its own backticks, the text cannot end the code block and add links or mentions.
    return `${heading}\n\n\`\`\`\n${text.replaceAll('`', "'")}\n\`\`\``;
}

const github = (env, path, content) => fetch(`https://api.github.com/repos/${env.REPOSITORY}/${path}`, {
    method: 'POST',
    headers: {
        Accept: 'application/vnd.github+json',
        Authorization: `Bearer ${env.GITHUB_TOKEN}`,
        // No API version: GitHub refuses a version that it no longer supports.
        'User-Agent': 'percentage-reports'
    },
    body: JSON.stringify(content)
});

async function hash(text) {
    const bytes = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)));
    return Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('');
}

const status = code => new Response(null, { status: code });
