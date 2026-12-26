// The browser sends the HttpOnly cookie. Cached user details are for display only.
const STORE = "cylog_session";

export const session = {
  get() {
    try {
      return JSON.parse(localStorage.getItem(STORE));
    } catch (e) {
      return null;
    }
  },
  set(value) {
    localStorage.setItem(STORE, JSON.stringify(value));
  },
  clear() {
    localStorage.removeItem(STORE);
  }
};

export class ApiError extends Error {
  constructor(status, code, message, field) {
    super(message);
    this.status = status;
    this.code = code;
    this.field = field;
  }
}

export function qs(params) {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params || {})) {
    if (value === undefined || value === null || value === "") continue;
    search.set(key, String(value));
  }
  const text = search.toString();
  return text ? "?" + text : "";
}

async function toError(res) {
  let code = "ERROR";
  let message = "Request failed (" + res.status + ").";
  let field = null;
  try {
    const data = await res.json();
    if (data && data.error) {
      code = data.error.code || code;
      message = data.error.message || message;
      field = data.error.field || null;
    }
  } catch (e) {
    if (res.status === 404 || res.status === 405) {
      message = "This feature is not available on the server yet.";
    }
  }
  return new ApiError(res.status, code, message, field);
}

// options.noRedirect: do not send the user to the login page on 401
export async function api(method, path, body, options) {
  const opts = options || {};
  const url = new URL(path, window.location.origin);
  if (url.origin !== window.location.origin || !url.pathname.startsWith("/api/")) {
    throw new TypeError("Expected a local /api/ path.");
  }
  const headers = {};
  if (opts.ifMatch) headers["If-Match"] = opts.ifMatch;
  const init = { method, headers, credentials: "same-origin", signal: opts.signal };
  if (body !== undefined && body !== null) {
    headers["Content-Type"] = "application/json";
    init.body = JSON.stringify(body);
  }

  const res = await fetch(url, init);
  const alert = document.getElementById("api-access-error");
  if (alert) alert.hidden = true;
  if (!res.ok) {
    const err = await toError(res);
    if (alert && [401, 403].includes(res.status)) {
      alert.textContent = err.message;
      alert.hidden = false;
    }
    if (res.status === 401 && !opts.noRedirect) {
      window.dispatchEvent(new Event("cylog:unauth"));
    }
    throw err;
  }
  opts.onVersion?.(res.headers.get("ETag"));
  if (res.status === 204) return null;
  if (res.headers.get("content-type")?.includes("text/csv")) return res.blob();
  const text = await res.text();
  if (!text) return null;
  try {
    return JSON.parse(text);
  } catch (e) {
    return text;
  }
}

window.cylogApi = (path, { method = "GET", body, signal } = {}) =>
  api(method, path, body, { signal });

// FR-009: download the CSV for the current filters
export async function downloadCsv(params) {
  const res = await fetch("/api/incidents/export" + qs(params), { credentials: "same-origin" });
  if (!res.ok) {
    const err = await toError(res);
    if (res.status === 401) window.dispatchEvent(new Event("cylog:unauth"));
    throw err;
  }
  const blob = await res.blob();
  const disposition = res.headers.get("Content-Disposition") || "";
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
  const name = match ? decodeURIComponent(match[1]) : "incidents-export.csv";

  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = name;
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
  return name;
}

// ---------- small data helpers ----------

// list endpoints may answer with an array or with { items: [...] }
export function list(data) {
  if (Array.isArray(data)) return data;
  if (data && typeof data === "object") {
    return data.items || data.notes || data.users || data.data || [];
  }
  return [];
}

let usersPromise = null;

export function resetCaches() {
  usersPromise = null;
}

// GET /api/users (IT Staff and Administrator only; Reporters get an empty list)
export function loadUsers() {
  if (!usersPromise) {
    usersPromise = api("GET", "/api/users", null, { noRedirect: true })
      .then(list)
      .catch((err) => {
        usersPromise = null;
        throw err;
      });
  }
  return usersPromise;
}

export function nameOf(users, id) {
  if (id === null || id === undefined || id === "") return "-";
  const found = users.find((u) => Number(u.user_id) === Number(id));
  return found ? found.full_name : "User #" + id;
}

export function isStaff(role) {
  return role === "IT Staff" || role === "Administrator";
}
