// The picker and the page script in a real browser, with made-up answers. Run: npm install && npm test. CHROME names another browser binary.
const { chromium } = require('playwright');
const fs = require('fs'),
	path = require('path');
const R = path.join(__dirname, '../../src/BlueBillywig.Sitecore/sitecore modules/');
let failed = 0;
const assert = (c, m) => {
	if (!c) {
		failed++;
	}
	console.log((c ? 'ok   ' : 'FAIL ') + m);
};
(async () => {
	const b = await chromium.launch({ executablePath: process.env.CHROME, args: ['--no-sandbox'] });
	const p = await b.newPage({ viewport: { width: 900, height: 700 } });
	p.on('pageerror', (e) => assert(false, 'page error: ' + e.message));
	const f = (n) => fs.readFileSync(R + n, 'utf8');
	let asked = [],
		fail = false;
	await p.route('**/*', (r) => {
		const u = new URL(r.request().url());
		asked.push(u.href);
		if (u.pathname.endsWith('Picker.ashx')) {
			const a = u.searchParams.get('action');
			if (fail) return r.fulfill({ status: 502, json: { error: 'The API key was refused.' } });
			if (a === 'playouts') return r.fulfill({ json: [{ value: 'default', label: 'Default playout' }] });
			if (a === 'thumbnail')
				return r.fulfill({
					contentType: 'image/svg+xml',
					body: '<svg xmlns="http://www.w3.org/2000/svg" width="160" height="90"><rect width="160" height="90" fill="teal"/></svg>',
				});
			const pg = +u.searchParams.get('page');
			return r.fulfill({
				json: {
					total: 30,
					page: pg,
					pageSize: 12,
					items: Array.from({ length: 12 }, (_, i) => ({
						id: pg * 100 + i + 1,
						title: '<b>Clip</b> ' + (pg * 100 + i + 1),
						length: 65,
						status: 'published',
						created: '2026-01-02T00:00',
						hasThumbnail: true,
					})),
				},
			});
		}
		if (u.pathname === '/picker')
			return r.fulfill({
				contentType: 'text/html',
				body: `<style>${f('Shell/BlueBillywig/picker.css')}</style><input id="VideoValueBox" style="display:none"><div class="bb-picker"></div><script>${f('Shell/BlueBillywig/picker.js')}</script>`,
			});
		if (u.pathname === '/bb-video.js') return r.fulfill({ contentType: 'text/javascript', body: f('Web/BlueBillywig/bb-video.js') });
		if (u.pathname === '/page') {
			const v = (id, a, src) =>
				`<div class="bb-video" data-bb-id="${id}" data-bb-src="${src || 'https://demo.bbvms.com/p/default/c/' + id + '.js'}" ${a}><button class="bb-video__play">Play</button><button class="bb-video__consent-button">Agree</button></div><script src="/bb-video.js"></script>`;
			return r.fulfill({
				contentType: 'text/html',
				body:
					`<style>${f('Web/BlueBillywig/bb-video.css')}</style>` +
					v(1, '') +
					v(2, 'data-bb-consent="required"') +
					v(4, '', 'https://evil.example/x.js') +
					`<div class="bb-video-chapters" data-bb-for="1"><button class="bb-video-chapter" data-bb-time="42">c</button></div><div class="bb-video-chapters" data-bb-for="2"><button class="bb-video-chapter" data-bb-time="7">c</button></div><div style="height:4000px"></div>` +
					v(3, 'data-bb-lazy="1"'),
			});
		}
		if (u.hostname.endsWith('bbvms.com'))
			return r.fulfill({
				contentType: 'text/javascript',
				body: `window.loaded=(window.loaded||[]).concat(document.currentScript.parentNode.className);window.bluebillywig={getPlayerInstance:i=>({seek:s=>window.seeked=[i,s]})}`,
			});
		return r.fulfill({ status: 404, body: '' });
	});
	const val = () => p.$eval('#VideoValueBox', (e) => e.value);
	await p.goto('http://cms.test/picker');
	await p.waitForSelector('.bb-picker__item');
	assert((await p.locator('.bb-picker__item').count()) === 12, '12 tiles');
	assert((await p.locator('.bb-picker__name b').count()) === 0, 'titles escaped');
	await p.locator('.bb-picker__item').nth(2).click();
	assert((await val()) === '{"type":"clip","id":3,"showTranscript":true,"showChapters":false,"lazyLoad":true}', 'choosing stores the defaults');
	await p.locator('.bb-picker__options select').selectOption('default');
	await p.getByLabel('Transcript').uncheck();
	assert((await val()) === '{"type":"clip","id":3,"showTranscript":false,"showChapters":false,"lazyLoad":true,"playout":"default"}', 'options are stored');
	assert((await p.locator('.bb-picker__meta').first().innerText()) === '1:05 \u00b7 published \u00b7 2026-01-02', 'separator survives any page encoding');
	await p.getByText('Next').click();
	await p.waitForSelector('[data-id="101"]');
	assert((await p.locator('.bb-picker__pager').innerText()).includes('Page 2 of 3'), 'paging');
	await p.getByPlaceholder('Search').fill('cat & dog');
	await p.waitForTimeout(500);
	assert(
		asked.some((u) => u.includes('q=cat%20%26%20dog') && u.includes('page=0')),
		'search query',
	);
	await p.getByLabel('What to show').selectOption('channel');
	await p.waitForTimeout(200);
	await p.locator('.bb-picker__item').first().click();
	assert((await val()) === '{"type":"channel","id":1,"height":"600px","lazyLoad":false}', 'a channel has its own options');
	await p.goto('http://cms.test/picker');
	fail = true;
	await p.getByLabel('What to show').selectOption('shorts');
	await p.waitForTimeout(300);
	assert((await p.locator('.bb-picker__status').innerText()) === 'The API key was refused.', 'error shown');
	asked = [];
	await p.goto('http://cms.test/page');
	await p.waitForTimeout(500);
	let bb = () => asked.filter((u) => u.includes('bbvms')).map((u) => u.split('/').pop());
	assert(bb().join() === '1.js', 'only consent-free visible player loads once');
	assert(!asked.some((u) => u.includes('evil')), 'untrusted source not loaded');
	await p.locator('[data-bb-for="1"] button').click();
	await p.waitForTimeout(400);
	assert((await p.evaluate(() => window.seeked + '')) === '1,42', 'chapter seek');
	await p.locator('[data-bb-for="2"] button').click();
	assert(!bb().includes('2.js') && (await p.evaluate(() => document.activeElement.className)) === 'bb-video__consent-button', 'a chapter asks for consent first');
	await p.locator('[data-bb-id="2"] .bb-video__consent-button').click();
	await p.waitForTimeout(300);
	assert(bb().includes('2.js'), 'consent click loads');
	assert(!bb().includes('3.js'), 'lazy waits');
	await p.evaluate(() => scrollTo(0, 9999));
	await p.waitForTimeout(400);
	assert(bb().includes('3.js'), 'lazy loads on scroll');
	assert(await p.evaluate(() => loaded.every((c) => c === 'bb-video__player')), 'players sit in the sized box');
	assert((await p.evaluate(() => document.cookie)) === '', 'the consent button counts for this page only');
	asked = [];
	await p.goto('http://cms.test/page');
	await p.waitForTimeout(400);
	assert(!bb().includes('2.js'), 'the next page asks again');
	await p.evaluate(() => BlueBillywigVideo.grantConsent());
	await p.waitForTimeout(300);
	assert(bb().includes('2.js'), 'grantConsent loads');
	asked = [];
	await p.goto('http://cms.test/page');
	await p.waitForTimeout(400);
	assert(bb().includes('2.js'), 'grantConsent lasts for the session');
	await p.evaluate(() => BlueBillywigVideo.revokeConsent());
	asked = [];
	await p.goto('http://cms.test/page');
	await p.waitForTimeout(400);
	assert(!bb().includes('2.js'), 'revokeConsent asks again');
	await b.close();
	process.exitCode = failed ? 1 : 0;
})().catch((e) => {
	console.error(e);
	process.exit(1);
});
