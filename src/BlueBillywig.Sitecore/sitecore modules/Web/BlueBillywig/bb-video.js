/*
 * Blue Billywig players: waits until a player is near the screen or clicked, asks for consent where the site requires it, and handles
 * the chapter buttons. Every player brings its own copy of this script tag, so running twice must be harmless.
 *
 * The button in the consent message counts for the page it is on, which is what the message says. For consent tools: call
 * window.BlueBillywigVideo.grantConsent() when the visitor agrees, which lasts for the browser session, and revokeConsent() when
 * they change their mind. A site can also set window.BlueBillywigVideoConsent = true before this script runs.
 */
(function () {
	'use strict';

	if (window.BlueBillywigVideo) {
		window.BlueBillywigVideo.scan();
		return;
	}

	var COOKIE = 'bb_consent';
	var HOSTS = ['bbvms.com', 'bluebillywig.eu', 'bluebillywig.com', 'bbovp.eu'];
	var pageConsent = false;
	var own = document.currentScript;
	var nonce = own ? own.nonce || own.getAttribute('nonce') || '' : '';
	var observer = 'IntersectionObserver' in window
		? new IntersectionObserver(function (entries) {
			entries.forEach(function (entry) {
				if (entry.isIntersecting) { load(entry.target); }
			});
		}, { rootMargin: '300px' })
		: null;

	// The attribute comes from stored content, so a script is only ever loaded from Blue Billywig.
	function isTrusted(source) {
		var url;
		try { url = new URL(source); } catch (e) { return false; }
		return url.protocol === 'https:' && !url.username && HOSTS.some(function (host) {
			return url.hostname === host || url.hostname.slice(-host.length - 1) === '.' + host;
		});
	}

	function hasConsent() {
		return pageConsent || window.BlueBillywigVideoConsent === true || document.cookie.split(/;\s*/).indexOf(COOKIE + '=1') >= 0;
	}

	function needsConsent(player) {
		return player.getAttribute('data-bb-consent') === 'required' && !hasConsent();
	}

	function load(player) {
		var source = player.getAttribute('data-bb-src');
		if (!source || needsConsent(player)) { return; }
		if (observer) { observer.unobserve(player); }
		player.removeAttribute('data-bb-src');
		if (!isTrusted(source)) { return; }

		var element;
		if (player.getAttribute('data-bb-kind') === 'iframe') {
			element = document.createElement('iframe');
			element.title = player.getAttribute('data-bb-title') || '';
			element.allow = 'autoplay; fullscreen';
			element.allowFullscreen = true;
		} else {
			element = document.createElement('script');
			if (nonce) { element.nonce = nonce; }
		}
		element.src = source;
		// The embed script puts the player where its own tag is, so it needs the sized box around it first.
		var box = document.createElement('div');
		box.className = 'bb-video__player';
		player.textContent = '';
		player.appendChild(box);
		box.appendChild(element);
	}

	function scan() {
		Array.prototype.forEach.call(document.querySelectorAll('.bb-video[data-bb-src]'), function (player) {
			if (needsConsent(player)) { return; }
			var waits = player.getAttribute('data-bb-consent') !== 'required' || player.getAttribute('data-bb-lazy') === '1';
			if (observer && waits) { observer.observe(player); } else { load(player); }
		});
	}

	function grantConsent() {
		// A session cookie: it is gone when the browser closes.
		document.cookie = COOKIE + '=1; Path=/; SameSite=Lax' + (location.protocol === 'https:' ? '; Secure' : '');
		scan();
	}

	function revokeConsent() {
		pageConsent = false;
		window.BlueBillywigVideoConsent = false;
		document.cookie = COOKIE + '=; Path=/; Max-Age=0; SameSite=Lax' + (location.protocol === 'https:' ? '; Secure' : '');
	}

	function seek(button) {
		var id = button.closest('.bb-video-chapters').getAttribute('data-bb-for');
		var player = document.querySelector('.bb-video[data-bb-id="' + id + '"]');
		if (!player) { return; }
		if (needsConsent(player)) {
			// Show the visitor what has to happen first.
			player.scrollIntoView({ block: 'center' });
			player.querySelector('.bb-video__consent-button').focus({ preventScroll: true });
			return;
		}
		load(player);
		var seconds = Number(button.getAttribute('data-bb-time'));
		var tries = 0;
		// The player may still have to load, so try for a while.
		(function attempt() {
			var api = window.bluebillywig;
			var instance = null;
			try { instance = api && api.getPlayerInstance ? api.getPlayerInstance(id) : null; } catch (e) { instance = null; }
			if (instance && typeof instance.seek === 'function') {
				instance.seek(seconds);
			} else if (++tries < 40) {
				setTimeout(attempt, 250);
			}
		})();
	}

	document.addEventListener('click', function (event) {
		var target = event.target && event.target.closest ? event.target.closest('.bb-video__play, .bb-video__consent-button, .bb-video-chapter') : null;
		if (!target) { return; }
		if (target.classList.contains('bb-video-chapter')) {
			seek(target);
		} else if (target.classList.contains('bb-video__consent-button')) {
			var player = target.closest('.bb-video');
			pageConsent = true;
			scan();
			load(player);
		} else {
			load(target.closest('.bb-video'));
		}
	});

	window.BlueBillywigVideo = { scan: scan, grantConsent: grantConsent, revokeConsent: revokeConsent };
	scan();
	if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', scan); }
})();
