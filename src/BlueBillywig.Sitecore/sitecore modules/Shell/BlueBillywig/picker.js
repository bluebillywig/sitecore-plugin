/* The inside of the video picker dialog. The choice is kept as JSON in the hidden VideoValueBox, which the server reads on "Insert". */
(function () {
	'use strict';

	var SERVICE = '/sitecore%20modules/Shell/BlueBillywig/Picker.ashx';
	var TYPES = { clip: 'Videos', channel: 'Channels', shorts: 'Shorts' };
	var DEFAULTS = {
		clip: { showTranscript: true, showChapters: false, lazyLoad: true },
		channel: { height: '600px', lazyLoad: false },
		shorts: { height: '700px', fullscreen: false }
	};
	var state = { type: 'clip', media: 'video', query: '', page: 0, value: null, playouts: [], request: 0 };
	var box, status, list, pager, options;

	function create(tag, properties, children) {
		var element = document.createElement(tag);
		Object.keys(properties || {}).forEach(function (name) {
			if (name in element) { element[name] = properties[name]; } else { element.setAttribute(name, properties[name]); }
		});
		(children || []).forEach(function (child) { element.appendChild(typeof child === 'string' ? document.createTextNode(child) : child); });
		return element;
	}

	function ask(parameters) {
		var query = Object.keys(parameters).map(function (name) { return name + '=' + encodeURIComponent(parameters[name]); }).join('&');
		return fetch(SERVICE + '?' + query, { credentials: 'same-origin' }).then(function (response) {
			return response.json().then(function (data) {
				if (!response.ok) { throw new Error(data.error || 'Something went wrong.'); }
				return data;
			}, function () {
				// A sign-in page comes with status 200; a server error does not.
				throw new Error(response.ok ? 'Your session may have ended. Sign in to Sitecore again.' : 'Sitecore answered with an error (' + response.status + ').');
			});
		});
	}

	function say(text, isError) {
		status.textContent = text;
		status.className = 'bb-picker__status' + (isError ? ' bb-picker__status--error' : '');
	}

	function store() {
		box.value = state.value ? JSON.stringify(state.value) : '';
	}

	function choose(id) {
		if (!state.value || state.value.id !== id || state.value.type !== state.type) {
			var value = { type: state.type, id: id };
			Object.keys(DEFAULTS[state.type]).forEach(function (name) { value[name] = DEFAULTS[state.type][name]; });
			state.value = value;
			store();
		}
		Array.prototype.forEach.call(list.children, function (item) {
			item.setAttribute('aria-pressed', String(Number(item.getAttribute('data-id')) === id));
		});
		showOptions();
	}

	function duration(seconds) {
		var minutes = Math.floor(seconds / 60);
		return minutes + ':' + ('0' + seconds % 60).slice(-2);
	}

	function tile(item) {
		var selected = !!state.value && state.value.type === state.type && state.value.id === item.id;
		var meta = [item.length ? duration(item.length) : '', item.status || '', (item.created || '').slice(0, 10)].filter(Boolean).join(' \u00b7 ');
		var children = [create('span', { className: 'bb-picker__name' }, [item.title]), create('span', { className: 'bb-picker__meta' }, [meta || 'ID ' + item.id])];
		if (state.type === 'clip') {
			var image = create('img', { className: 'bb-picker__image', alt: '', loading: 'lazy' });
			if (item.hasThumbnail) { image.src = SERVICE + '?action=thumbnail&id=' + item.id; }
			children.unshift(image);
		}
		var button = create('button', { type: 'button', className: 'bb-picker__item', 'data-id': item.id, 'aria-pressed': String(selected) }, children);
		button.addEventListener('click', function () { choose(item.id); });
		return button;
	}

	function showPager(data) {
		var pages = Math.max(1, Math.ceil(data.total / data.pageSize));
		var previous = create('button', { type: 'button', disabled: data.page === 0 }, ['Previous']);
		var next = create('button', { type: 'button', disabled: data.page + 1 >= pages }, ['Next']);
		previous.addEventListener('click', function () { search(state.page - 1); });
		next.addEventListener('click', function () { search(state.page + 1); });
		pager.textContent = '';
		[previous, create('span', {}, ['Page ' + (data.page + 1) + ' of ' + pages]), next].forEach(function (element) { pager.appendChild(element); });
	}

	function search(page) {
		var request = ++state.request;
		state.page = page;
		say('Loading\u2026');
		ask({ action: 'search', type: state.type, media: state.media, q: state.query, page: page }).then(function (data) {
			// A slower answer to an older question must not replace a newer one.
			if (request !== state.request) { return; }
			list.textContent = '';
			data.items.forEach(function (item) { list.appendChild(tile(item)); });
			say(data.items.length ? data.total + ' found' : 'Nothing found.');
			showPager(data);
		}).catch(function (error) {
			if (request !== state.request) { return; }
			list.textContent = '';
			pager.textContent = '';
			say(error.message, true);
		});
	}

	function check(name, label) {
		var input = create('input', { type: 'checkbox', checked: state.value[name] === true });
		input.addEventListener('change', function () { state.value[name] = input.checked; store(); });
		return create('label', {}, [input, label]);
	}

	function showOptions() {
		options.textContent = '';
		options.hidden = !state.value;
		if (!state.value) { return; }
		options.appendChild(create('strong', {}, ['Chosen: ' + state.value.type + ' ' + state.value.id]));
		if (state.value.type === 'clip') {
			var known = state.playouts.slice();
			var current = state.value.playout || '';
			if (current && !known.some(function (p) { return p.value === current; })) { known.push({ value: current, label: current }); }
			var select = create('select', {}, [create('option', { value: '' }, ['Site default'])].concat(known.map(function (p) {
				return create('option', { value: p.value }, [p.label]);
			})));
			select.value = current;
			select.addEventListener('change', function () {
				if (select.value) { state.value.playout = select.value; } else { delete state.value.playout; }
				store();
			});
			options.appendChild(create('label', {}, ['Playout', select]));
			options.appendChild(check('showTranscript', 'Transcript'));
			options.appendChild(check('showChapters', 'Chapters'));
		} else {
			var height = create('input', { type: 'text', value: state.value.height || '', size: 8, pattern: '[0-9]{1,4}(\\.[0-9]{1,2})?(px|vh|em|rem|%)', title: 'A number with px, vh, em, rem or %, such as 600px' });
			height.addEventListener('input', function () {
				if (height.checkValidity() && height.value) { state.value.height = height.value; store(); }
			});
			options.appendChild(create('label', {}, ['Height', height]));
		}
		options.appendChild(state.value.type === 'shorts' ? check('fullscreen', 'Full width') : check('lazyLoad', 'Load when visible'));
	}

	function start() {
		var host = document.querySelector('.bb-picker');
		box = document.getElementById('VideoValueBox');
		if (!host || !box || host.getAttribute('data-ready')) { return; }
		host.setAttribute('data-ready', '1');
		try { state.value = box.value ? JSON.parse(box.value) : null; } catch (error) { state.value = null; }
		if (state.value) { state.type = state.value.type; }

		var type = create('select', { 'aria-label': 'What to show' }, Object.keys(TYPES).map(function (name) { return create('option', { value: name }, [TYPES[name]]); }));
		var media = create('select', { 'aria-label': 'Media type' }, [create('option', { value: 'video' }, ['Video']), create('option', { value: 'audio' }, ['Audio'])]);
		var input = create('input', { type: 'search', placeholder: 'Search', 'aria-label': 'Search' });
		var timer;
		type.value = state.type;
		media.hidden = state.type !== 'clip';
		type.addEventListener('change', function () { state.type = type.value; media.hidden = state.type !== 'clip'; search(0); });
		media.addEventListener('change', function () { state.media = media.value; search(0); });
		input.addEventListener('input', function () {
			clearTimeout(timer);
			timer = setTimeout(function () { state.query = input.value; search(0); }, 300);
		});
		// Enter would press the dialog's own Insert button.
		input.addEventListener('keydown', function (event) {
			if (event.key === 'Enter') { event.preventDefault(); event.stopPropagation(); clearTimeout(timer); state.query = input.value; search(0); }
		});

		status = create('p', { className: 'bb-picker__status', role: 'status' });
		list = create('div', { className: 'bb-picker__list' });
		pager = create('div', { className: 'bb-picker__pager' });
		options = create('div', { className: 'bb-picker__options' });
		[create('div', { className: 'bb-picker__bar' }, [type, media, input]), options, status, list, pager].forEach(function (element) { host.appendChild(element); });
		showOptions();
		search(0);
		// Without the list the site default still works, so a failure here is not worth a message.
		ask({ action: 'playouts' }).then(function (playouts) { state.playouts = playouts; if (state.value && state.value.type === 'clip') { showOptions(); } }, function () { });
	}

	if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', start); } else { start(); }
})();
