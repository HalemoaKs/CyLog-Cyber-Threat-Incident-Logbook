// JSON requests and CSV downloads share the browser's HttpOnly session cookie.
window.cylogApi = async function (path, { method = 'GET', body, signal } = {}) {
    const url = new URL(path, window.location.origin);
    if (url.origin !== window.location.origin || !url.pathname.startsWith('/api/')) {
        throw new TypeError('Expected a local /api/ path.');
    }

    const response = await fetch(url, {
        method,
        signal,
        credentials: 'same-origin',
        headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
        body: body === undefined ? undefined : JSON.stringify(body)
    });
    const alert = document.getElementById('api-access-error');
    const json = response.headers.get('content-type')?.includes('application/json');
    const data = json ? await response.json() : null;
    if (!response.ok) {
        const { code, message } = data?.error ?? {};
        const fallback = response.status === 401 ? 'Please sign in again.'
            : response.status === 403 ? 'You do not have permission to view this page.'
            : 'Something went wrong. Please try again.';
        if (alert && (response.status === 401 || response.status === 403)) {
            alert.textContent = message || fallback;
            alert.hidden = false;
        }
        throw Object.assign(new Error(message || fallback), { status: response.status, code });
    }
    if (alert) alert.hidden = true;
    if (response.status === 204) return null;
    return json ? data : response.blob();
};
