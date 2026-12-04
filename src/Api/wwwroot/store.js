const find = selector => document.querySelector(selector);
const currency = new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' });
const categories = ['Одяг', 'Взуття', 'Аксесуари', 'Дім', 'Інше'];
const catalogState = find('#catalog-state');
const productGrid = find('#products');
const saleDialog = find('#sale-dialog');
const menuDialog = find('#menu-dialog');
const reserveDialog = find('#reserve-dialog');
const moderationDialog = find('#moderation-dialog');
const authDialog = find('#auth-dialog');
const saleForm = find('#sale-form');
const reserveForm = find('#reserve-form');
let listings = [];
let catalogLoaded = false;
let selectedCategory = '';
let reservationListing;
let clerk;

async function request(path, { method = 'GET', data, token } = {}) {
    const headers = { Accept: 'application/json' };
    if (data !== undefined) headers['Content-Type'] = 'application/json';
    if (token) headers.Authorization = 'Bearer ' + token;
    const response = await fetch(path, { method, headers, body: data === undefined ? undefined : JSON.stringify(data) });
    const payload = await response.json().catch(() => null);
    if (response.ok) return payload;

    const validationMessage = Object.values(payload?.errors ?? {}).flat()[0];
    const errors = { 401: 'Увійди через Clerk.', 403: 'Для цього потрібен доступ адміністратора.',
        409: 'Стан оголошення змінився або ця дія більше недоступна.' };
    throw new Error(validationMessage ?? errors[response.status] ?? payload?.title ?? 'Не вдалося виконати запит.');
}

function renderCatalog() {
    if (!catalogLoaded) return;
    const search = find('#search').value.trim().toLocaleLowerCase('uk-UA');
    const visible = listings.filter(listing => listing.status === 'Approved' &&
        (selectedCategory === '' || String(listing.category) === selectedCategory) &&
        listing.title.toLocaleLowerCase('uk-UA').includes(search));
    const sort = find('#sort').value;
    if (sort === 'lowest') visible.sort((a, b) => a.price - b.price);
    if (sort === 'highest') visible.sort((a, b) => b.price - a.price);
    if (sort === 'newest') visible.sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt));
    productGrid.replaceChildren();
    catalogState.textContent = visible.length ? 'Результати: ' + visible.length :
        (search || selectedCategory !== '' ? 'За цими умовами оголошень немає.' : 'Схвалених оголошень поки немає.');
    for (const listing of visible) {
        const card = find('#card').content.firstElementChild.cloneNode(true);
        card.dataset.category = listing.category;
        card.querySelector('.card-art span').textContent = categories[listing.category] ?? 'REWEAR';
        card.querySelector('h3').textContent = listing.title;
        card.querySelector('.price').textContent = currency.format(listing.price);
        card.querySelector('.quantity').textContent = 'Доступно · ' + listing.availableQuantity;
        const button = card.querySelector('button');
        button.disabled = listing.availableQuantity < 1;
        if (button.disabled) button.textContent = 'Уже заброньовано';
        button.addEventListener('click', () => {
            reservationListing = listing;
            reserveForm.reset();
            reserveForm.elements.quantity.max = listing.availableQuantity;
            reserveForm.querySelector('button[type=submit]').disabled = false;
            find('#reserve-title').textContent = listing.title + ' · ' + currency.format(listing.price);
            find('#reserve-state').textContent = '';
            reserveDialog.showModal();
        });
        productGrid.append(card);
    }
}

async function loadCatalog() {
    try {
        listings = await request('/listings');
        catalogLoaded = true;
        renderCatalog();
    } catch {
        catalogState.textContent = 'Каталог недоступний. Онови сторінку, щоб повторити спробу.';
    }
}

function renderPending() {
    const target = find('#pending');
    const pending = listings.filter(listing => listing.status === 'Pending');
    target.replaceChildren();
    if (!pending.length) {
        target.textContent = 'Черга порожня.';
        return;
    }
    for (const listing of pending) {
        const form = document.createElement('form');
        form.className = 'moderation-item';
        const title = document.createElement('h3');
        title.textContent = listing.title + ' · ' + currency.format(listing.price);
        const reasonLabel = document.createElement('label');
        reasonLabel.textContent = 'Причина відхилення';
        const reason = document.createElement('input');
        reason.maxLength = 500;
        reasonLabel.append(reason);
        const actions = document.createElement('div');
        actions.className = 'decision';
        for (const [action, label, style] of [['approve', 'Схвалити', 'solid'], ['reject', 'Відхилити', 'outline']]) {
            const button = document.createElement('button');
            button.type = 'submit';
            button.value = action;
            button.className = style;
            button.textContent = label;
            actions.append(button);
        }
        form.append(title, reasonLabel, actions);
        form.addEventListener('submit', async event => {
            event.preventDefault();
            const action = event.submitter.value;
            const state = find('#moderation-state');
            if (action === 'reject' && !reason.value.trim()) {
                state.textContent = 'Вкажи причину відхилення.';
                reason.focus();
                return;
            }
            const buttons = [...actions.querySelectorAll('button')];
            buttons.forEach(button => button.disabled = true);
            try {
                const token = await clerk.session.getToken();
                await request('/listings/' + listing.id + '/' + action,
                    { method: 'POST', token, data: action === 'reject' ? { reason: reason.value.trim() } : undefined });
                await loadCatalog();
                renderPending();
                state.textContent = action === 'approve' ? 'Оголошення схвалено.' : 'Оголошення відхилено.';
            } catch (error) {
                state.textContent = error.message;
            } finally {
                buttons.forEach(button => button.disabled = false);
            }
        });
        target.append(form);
    }
}

function loadScript(url, attributes = {}) {
    return new Promise((resolve, reject) => {
        const script = document.createElement('script');
        script.src = url;
        script.crossOrigin = 'anonymous';
        for (const [key, value] of Object.entries(attributes)) script.setAttribute(key, value);
        script.onload = resolve;
        script.onerror = reject;
        document.head.append(script);
    });
}

async function setupClerk() {
    const state = find('#auth-state');
    try {
        const config = await request('/ui/config');
        if (!config.publishableKey || !config.issuer) {
            state.textContent = 'Вхід стане доступним після налаштування Clerk.';
            return;
        }

        await loadScript(config.issuer + '/npm/@clerk/ui@1/dist/ui.browser.js');
        await loadScript(config.issuer + '/npm/@clerk/clerk-js@6/dist/clerk.browser.js',
            { 'data-clerk-publishable-key': config.publishableKey });
        clerk = window.Clerk;
        await clerk.load({ ui: { ClerkUI: window.__internal_ClerkUICtor } });
        state.hidden = true;
        if (clerk.session) {
            find('#account').hidden = false;
            find('#sign-in').hidden = true;
            clerk.mountUserButton(find('#account'));
            try {
                const token = await clerk.session.getToken();
                await request('/ui/moderation-access', { token });
                find('#moderation-open').hidden = false;
            } catch {
                find('#moderation-open').hidden = true;
            }
        } else {
            clerk.mountSignIn(find('#auth-widget'), { forceRedirectUrl: window.location.origin });
        }
    } catch {
        state.textContent = 'Clerk зараз недоступний. Онови сторінку й спробуй знову.';
    }
}

const categoryButtons = [find('#categories'), find('#drawer-categories')];
const allCategories = [['', 'Усі речі'], ...categories.map((label, index) => [String(index), label])];

function selectCategory(value) {
    selectedCategory = value;
    const label = allCategories.find(([key]) => key === value)[1];
    find('#catalog-title').textContent = value === '' ? 'Каталог' : label;
    for (const group of categoryButtons) {
        for (const button of group.children) {
            button.setAttribute('aria-pressed', String(button.dataset.value === value));
        }
    }
    renderCatalog();
}

for (const group of categoryButtons) {
    for (const [value, label] of allCategories) {
        const button = document.createElement('button');
        button.type = 'button';
        button.textContent = label;
        button.dataset.value = value;
        button.addEventListener('click', () => {
            selectCategory(value);
            if (menuDialog.open) menuDialog.close();
        });
        group.append(button);
    }
}
selectCategory('');
find('#menu-open').addEventListener('click', () => menuDialog.showModal());
menuDialog.addEventListener('click', event => {
    if (event.target !== menuDialog) return;
    const bounds = menuDialog.getBoundingClientRect();
    if (event.clientX > bounds.right) menuDialog.close();
});
find('#menu-search').addEventListener('click', () => {
    menuDialog.close();
    find('#search').focus();
});
for (const button of document.querySelectorAll('.look')) {
    button.addEventListener('click', () => {
        find('#search').value = '';
        selectCategory(button.dataset.value);
        window.scrollTo(0, 0);
        find('#catalog-title').focus({ preventScroll: true });
    });
}
find('#search').addEventListener('input', renderCatalog);
find('#sort').addEventListener('change', renderCatalog);
find('#sign-in').addEventListener('click', () => authDialog.showModal());
find('#sell').addEventListener('click', () => {
    saleForm.reset();
    find('#sale-state').textContent = '';
    saleDialog.showModal();
});
find('#moderation-open').addEventListener('click', async () => {
    find('#moderation-state').textContent = '';
    moderationDialog.showModal();
    await loadCatalog();
    renderPending();
});
for (const dialog of document.querySelectorAll('dialog')) {
    dialog.querySelector('.close').addEventListener('click', () => dialog.close());
}
saleForm.addEventListener('submit', async event => {
    event.preventDefault();
    const values = new FormData(saleForm);
    const state = find('#sale-state');
    const button = saleForm.querySelector('button[type=submit]');
    button.disabled = true;
    try {
        const data = { title: String(values.get('title')).trim(), category: Number(values.get('category')),
            price: Number(values.get('price')), quantity: Number(values.get('quantity')), availableSince: new Date().toISOString() };
        await request('/listings', { method: 'POST', data });
        state.textContent = 'Оголошення надіслано на модерацію.';
        saleForm.reset();
        await loadCatalog();
    } catch (error) {
        state.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});
reserveForm.addEventListener('submit', async event => {
    event.preventDefault();
    const state = find('#reserve-state');
    const button = reserveForm.querySelector('button[type=submit]');
    button.disabled = true;
    try {
        const quantity = Number(new FormData(reserveForm).get('quantity'));
        const reservation = await request('/listings/' + reservationListing.id + '/reservations',
            { method: 'POST', data: { quantity } });
        state.textContent = 'Заброньовано. Номер бронювання · ' + reservation.id;
        await loadCatalog();
    } catch (error) {
        state.textContent = error.message;
        button.disabled = false;
        await loadCatalog();
    }
});
loadCatalog();
setupClerk();
