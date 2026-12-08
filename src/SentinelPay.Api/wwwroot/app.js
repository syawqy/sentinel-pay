const $ = (sel) => document.querySelector(sel);

const esc = (s) => String(s ?? "")
  .replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;")
  .replaceAll('"', "&quot;");

const shortId = (s) => String(s ?? "").slice(0, 8);
const fmtTime = (s) => s ? new Date(s).toLocaleTimeString() : "—";

async function api(path, options = {}) {
  const { headers, ...rest } = options;
  const res = await fetch(path, {
    ...rest,
    headers: { "Content-Type": "application/json", ...(headers || {}) },
  });
  const text = await res.text();
  let body = null;
  try { body = text ? JSON.parse(text) : null; } catch { body = text; }
  return { status: res.status, headers: res.headers, body };
}
function uuid() {
  return crypto.randomUUID
    ? crypto.randomUUID()
    : "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (c) => {
        const r = (Math.random() * 16) | 0;
        return (c === "x" ? r : (r & 0x3) | 0x8).toString(16);
      });
}

/* ---------------- payment form + idempotency demo ---------------- */

let lastRequest = null; // { body, key } for the replay button

function renderResult(status, body, replayed) {
  const box = $("#payment-result");
  box.hidden = false;
  const badge = $("#result-badge");
  replayed = replayed || body?.replayed === true;
  badge.textContent = replayed ? "REPLAYED (stored response, no new transaction)" : "CREATED (new transaction + outbox row)";
  badge.className = "badge " + (replayed ? "replay" : "ok");
  $("#result-meta").textContent = `HTTP ${status} · key ${shortId(body?.idempotencyKey || "")}… · id ${shortId(body?.id)}…`;
  $("#result-json").textContent = JSON.stringify(body, null, 2);
}

$("#regen").addEventListener("click", () => { $("#idem-key").value = uuid(); });

$("#payment-form").addEventListener("submit", async (ev) => {
  ev.preventDefault();
  const key = $("#idem-key").value || uuid();
  $("#idem-key").value = key;
  const body = {
    amount: Number($("#amount").value),
    currency: $("#currency").value,
    description: $("#description").value || null,
  };
  lastRequest = { body, key };
  const result = await api("/api/payments", {
    method: "POST",
    headers: { "Idempotency-Key": key },
    body: JSON.stringify(body),
  });
  renderResult(result.status, result.body, result.headers.get("x-idempotent-replay") === "true");
  $("#replay").disabled = false;
  refreshAll();
});

$("#replay").addEventListener("click", async () => {
  if (!lastRequest) return;
  const result = await api("/api/payments", {
    method: "POST",
    headers: { "Idempotency-Key": lastRequest.key },
    body: JSON.stringify(lastRequest.body),
  });
  renderResult(result.status, result.body, result.headers.get("x-idempotent-replay") === "true");
  refreshAll();
});

/* ---------------- tables ---------------- */

function badge(status) {
  const cls = {
    Pending: "pending", Delivered: "ok", DeadLetter: "dead",
    Succeeded: "ok", Completed: "ok", Failed: "dead",
  }[status] || "muted";
  return `<span class="badge ${cls}">${esc(status)}</span>`;
}

async function refreshPayments() {
  const { body } = await api("/api/payments?limit=20");
  const rows = (body || []).map((p) => `
    <tr>
      <td class="mono">${shortId(p.id)}</td>
      <td>${p.amount.toLocaleString()} ${esc(p.currency)}</td>
      <td>${badge(p.status)}</td>
      <td class="mono muted">${shortId(p.idempotencyKey)}…</td>
      <td>${p.replayed ? '<span class="badge replay">yes</span>' : "—"}</td>
      <td>${fmtTime(p.createdAtUtc)}</td>
    </tr>`).join("");
  $("#payments-table tbody").innerHTML = rows || `<tr><td colspan="6" class="muted">No payments yet.</td></tr>`;
}

async function refreshOutbox() {
  const { body } = await api("/api/outbox");
  const rows = (body || []).map((m) => `
    <tr>
      <td class="mono">${esc(m.eventType)}</td>
      <td>${badge(m.status)}</td>
      <td>${m.attemptCount}</td>
      <td class="mono muted">${esc(m.endpointUrl || "—")}</td>
      <td class="muted">${esc(m.lastError || "—")}</td>
      <td>${fmtTime(m.createdAtUtc)}</td>
    </tr>`).join("");
  $("#outbox-table tbody").innerHTML = rows || `<tr><td colspan="6" class="muted">Outbox empty — create a payment.</td></tr>`;
}

async function refreshWebhooks() {
  const { body } = await api("/api/webhooks");
  const rows = (body || []).map((w) => `
    <tr>
      <td class="mono">${esc(w.url)}</td>
      <td>${w.isActive ? '<span class="badge ok">yes</span>' : '<span class="badge muted">no</span>'}</td>
      <td>${fmtTime(w.createdAtUtc)}</td>
    </tr>`).join("");
  $("#webhooks-table tbody").innerHTML = rows || `<tr><td colspan="3" class="muted">No endpoints registered.</td></tr>`;
}

async function refreshInbox() {
  const { body } = await api("/sandbox/webhook/deliveries?count=10");
  const rows = (body || []).map((d) => `
    <tr>
      <td>${fmtTime(d.receivedAtUtc)}</td>
      <td>${d.signatureValid ? '<span class="badge ok">valid</span>' : '<span class="badge dead">invalid</span>'}</td>
      <td class="mono muted">${esc(String(d.body).slice(0, 90))}…</td>
    </tr>`).join("");
  $("#inbox-table tbody").innerHTML = rows || `<tr><td colspan="3" class="muted">No deliveries received yet.</td></tr>`;
}

$("#webhook-form").addEventListener("submit", async (ev) => {
  ev.preventDefault();
  await api("/api/webhooks", {
    method: "POST",
    body: JSON.stringify({ url: $("#hook-url").value, secret: $("#hook-secret").value }),
  });
  refreshWebhooks();
});

function refreshAll() {
  refreshPayments();
  refreshOutbox();
  refreshWebhooks();
  refreshInbox();
}

$("#idem-key").value = uuid();
refreshAll();
setInterval(refreshOutbox, 3000);
setInterval(refreshInbox, 3000);
setInterval(refreshPayments, 5000);