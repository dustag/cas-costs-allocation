// Integration tests of the Worker: every request goes through its fetch handler, with a local D1 database.
import { SELF } from "cloudflare:test";
import { env } from "cloudflare:workers";
import { describe, expect, it } from "vitest";
import { deleteExpired, MAX_PEOPLE, MAX_SHARED, RETENTION_MS, sha256 } from "../src/common";

const BASE = "https://fraiscas.example";

/** A document with a CdC (1) and two participants (2, 3). */
function sampleDocument(people = [
  { ShareId: 1, IsLeader: true },
  { ShareId: 2, IsLeader: false },
  { ShareId: 3, IsLeader: false },
]) {
  return { Date: "2027-07-03T00:00:00", People: people, Expenses: [{ kind: "car", ShareId: 1, Kilometers: 250 }] };
}

/** Sends a JSON request to the Worker. */
function call(method: string, path: string, token?: string, body?: unknown, headers: Record<string, string> = {}) {
  return SELF.fetch(BASE + path, {
    method,
    headers: {
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...headers,
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
}

/** Creates a course with an owner token and one token per person; returns the id and the tokens. */
async function createSample() {
  // Unique per course, like the random tokens of the app.
  const n = crypto.randomUUID();
  const tokens = { owner: `owner-${n}`, cdc: `cdc-${n}`, reader: `reader-${n}`, other: `other-${n}` };
  const response = await call("POST", "/courses", undefined, {
    document: sampleDocument(),
    privateBlob: "cHJpdmF0ZQ",
    editorBlob: "ZWRpdG9y",
    ownerTokenHash: await sha256(tokens.owner),
    tokens: [
      { personId: 1, tokenHash: await sha256(tokens.cdc) },
      { personId: 2, tokenHash: await sha256(tokens.reader) },
      { personId: 3, tokenHash: await sha256(tokens.other) },
    ],
  });
  expect(response.status).toBe(201);
  const { id, revision } = await response.json<{ id: number; revision: number }>();
  expect(revision).toBe(1);
  return { id, tokens };
}

describe("courses", () => {
  it("creates a course with a random 53-bit id", async () => {
    const { id } = await createSample();
    expect(Number.isSafeInteger(id)).toBe(true);
    expect(id).toBeGreaterThan(0);
  });

  it("returns the course with the role of each token", async () => {
    const { id, tokens } = await createSample();

    const owner = await (await call("GET", `/courses/${id}`, tokens.owner)).json<any>();
    expect(owner).toMatchObject({ revision: 1, role: "owner", personId: null, privateBlob: "cHJpdmF0ZQ", editorBlob: "ZWRpdG9y" });
    expect(owner.document.People).toHaveLength(3);

    const cdc = await (await call("GET", `/courses/${id}`, tokens.cdc)).json<any>();
    expect(cdc).toMatchObject({ role: "editor", personId: 1, editorBlob: "ZWRpdG9y" });

    const reader = await (await call("GET", `/courses/${id}`, tokens.reader)).json<any>();
    expect(reader).toMatchObject({ role: "reader", personId: 2, editorBlob: null });
  });

  it("refuses a missing, wrong or other-course token with the same answer", async () => {
    const { id, tokens } = await createSample();
    const second = await createSample();
    expect((await call("GET", `/courses/${id}`)).status).toBe(401);
    expect((await call("GET", `/courses/${id}`, "wrong")).status).toBe(401);
    expect((await call("GET", `/courses/${second.id}`, tokens.reader)).status).toBe(401);
    expect((await call("GET", `/courses/123`, tokens.reader)).status).toBe(401);
  });

  it("answers 304 when the revision has not changed", async () => {
    const { id, tokens } = await createSample();
    const response = await call("GET", `/courses/${id}`, tokens.reader, undefined, { "If-None-Match": '"1"' });
    expect(response.status).toBe(304);
  });

  it("lets a CdC change the course and bumps the revision", async () => {
    const { id, tokens } = await createSample();
    const response = await call("PUT", `/courses/${id}`, tokens.cdc,
      { document: sampleDocument(), privateBlob: "bmV3" }, { "If-Match": '"1"' });
    expect(response.status).toBe(200);
    expect(await response.json()).toEqual({ revision: 2 });

    const course = await (await call("GET", `/courses/${id}`, tokens.reader)).json<any>();
    expect(course).toMatchObject({ revision: 2, privateBlob: "bmV3" });
    // The editor blob is kept when a change does not send it.
    const owner = await (await call("GET", `/courses/${id}`, tokens.owner)).json<any>();
    expect(owner.editorBlob).toBe("ZWRpdG9y");
  });

  it("refuses a change from a participant", async () => {
    const { id, tokens } = await createSample();
    const response = await call("PUT", `/courses/${id}`, tokens.reader,
      { document: sampleDocument(), privateBlob: "bmV3" }, { "If-Match": '"1"' });
    expect(response.status).toBe(403);
  });

  it("answers 409 with the current course when the change is based on an old revision", async () => {
    const { id, tokens } = await createSample();
    await call("PUT", `/courses/${id}`, tokens.owner, { document: sampleDocument(), privateBlob: "djI" }, { "If-Match": '"1"' });

    const response = await call("PUT", `/courses/${id}`, tokens.cdc,
      { document: sampleDocument(), privateBlob: "djM" }, { "If-Match": '"1"' });
    expect(response.status).toBe(409);
    expect(await response.json()).toMatchObject({ revision: 2, privateBlob: "djI" });
  });

  it("requires If-Match on a change", async () => {
    const { id, tokens } = await createSample();
    const response = await call("PUT", `/courses/${id}`, tokens.cdc, { document: sampleDocument(), privateBlob: "eA" });
    expect(response.status).toBe(428);
  });

  it("revokes a person removed from the course, and changes rights when the CdC flag changes", async () => {
    const { id, tokens } = await createSample();
    await call("PUT", `/courses/${id}`, tokens.owner, {
      document: sampleDocument([{ ShareId: 1, IsLeader: false }, { ShareId: 2, IsLeader: true }]),
      privateBlob: "eA",
    }, { "If-Match": '"1"' });

    expect((await call("GET", `/courses/${id}`, tokens.other)).status).toBe(401); // person 3 removed: token deleted
    expect((await (await call("GET", `/courses/${id}`, tokens.cdc)).json<any>()).role).toBe("reader");
    expect((await (await call("GET", `/courses/${id}`, tokens.reader)).json<any>()).role).toBe("editor");
  });

  it("replaces a person's token, which revokes the old one", async () => {
    const { id, tokens } = await createSample();
    const response = await call("PUT", `/courses/${id}/tokens`, tokens.cdc,
      { tokens: [{ personId: 2, tokenHash: await sha256("new-reader-token") }] });
    expect(response.status).toBe(204);

    expect((await call("GET", `/courses/${id}`, tokens.reader)).status).toBe(401);
    expect((await call("GET", `/courses/${id}`, "new-reader-token")).status).toBe(200);
  });

  it("refuses tokens from a participant or for an unknown person", async () => {
    const { id, tokens } = await createSample();
    const hash = await sha256("x");
    expect((await call("PUT", `/courses/${id}/tokens`, tokens.reader, { tokens: [{ personId: 2, tokenHash: hash }] })).status).toBe(403);
    expect((await call("PUT", `/courses/${id}/tokens`, tokens.cdc, { tokens: [{ personId: 9, tokenHash: hash }] })).status).toBe(400);
  });

  it("lets only the owner delete the course", async () => {
    const { id, tokens } = await createSample();
    expect((await call("DELETE", `/courses/${id}`, tokens.cdc)).status).toBe(403);
    expect((await call("DELETE", `/courses/${id}`, tokens.owner)).status).toBe(204);
    expect((await call("GET", `/courses/${id}`, tokens.owner)).status).toBe(401);
    const left = await env.DB.prepare("SELECT COUNT(*) AS n FROM tokens WHERE course_id = ?").bind(id).first<{ n: number }>();
    expect(left?.n).toBe(0);
  });
});

describe("shared expenses", () => {
  /** A shared expense document, as the app sends it (the label is in the blob). */
  function expense(uid = crypto.randomUUID(), amount = 84) {
    return { document: { Id: uid, Amount: amount, PayerId: "p", ForIds: ["a", "b"] }, blob: "bGFiZWw" };
  }

  it("lets any member add one, numbered by the server with the caller as author", async () => {
    const { id, tokens } = await createSample();
    const first = await call("POST", `/courses/${id}/shared`, tokens.reader, expense());
    expect(first.status).toBe(201);
    expect(await first.json()).toEqual({ id: 1, sharedRevision: 1 });
    const second = await call("POST", `/courses/${id}/shared`, tokens.owner, expense());
    expect(await second.json()).toEqual({ id: 2, sharedRevision: 2 });

    const course = await (await call("GET", `/courses/${id}`, tokens.other)).json<any>();
    expect(course.sharedRevision).toBe(2);
    expect(course.shared).toMatchObject([{ id: 1, author: 2, blob: "bGFiZWw" }, { id: 2, author: null }]);
    expect(course.shared[0].document.Amount).toBe(84);
  });

  it("returns the same number when the same expense is sent again", async () => {
    const { id, tokens } = await createSample();
    const body = expense();
    await call("POST", `/courses/${id}/shared`, tokens.reader, body);
    const again = await call("POST", `/courses/${id}/shared`, tokens.reader, body);
    expect(again.status).toBe(200);
    expect(await again.json()).toEqual({ id: 1, sharedRevision: 1 });
  });

  it("lets only the author or a CdC change or delete one", async () => {
    const { id, tokens } = await createSample();
    const uid = crypto.randomUUID();
    await call("POST", `/courses/${id}/shared`, tokens.reader, expense(uid));

    expect((await call("PUT", `/courses/${id}/shared/1`, tokens.other, expense(uid, 1))).status).toBe(403);
    expect((await call("DELETE", `/courses/${id}/shared/1`, tokens.other)).status).toBe(403);
    const mine = await call("PUT", `/courses/${id}/shared/1`, tokens.reader, expense(uid, 90));
    expect(await mine.json()).toEqual({ sharedRevision: 2 });
    expect((await call("PUT", `/courses/${id}/shared/1`, tokens.cdc, expense(uid, 95))).status).toBe(200);
    expect((await call("PUT", `/courses/${id}/shared/1`, tokens.cdc, expense(crypto.randomUUID()))).status).toBe(400);

    const course = await (await call("GET", `/courses/${id}`, tokens.reader)).json<any>();
    expect(course.shared[0].document.Amount).toBe(95);
    expect((await call("DELETE", `/courses/${id}/shared/1`, tokens.cdc)).status).toBe(204);
    expect((await call("DELETE", `/courses/${id}/shared/1`, tokens.cdc)).status).toBe(404);
  });

  it("keeps an expense of the owner out of the participants' reach", async () => {
    const { id, tokens } = await createSample();
    const uid = crypto.randomUUID();
    await call("POST", `/courses/${id}/shared`, tokens.owner, expense(uid));
    expect((await call("PUT", `/courses/${id}/shared/1`, tokens.reader, expense(uid, 1))).status).toBe(403);
  });

  it("answers 304 until a shared expense changes, and still understands the revision alone", async () => {
    const { id, tokens } = await createSample();
    expect((await call("GET", `/courses/${id}`, tokens.reader, undefined, { "If-None-Match": '"1.0"' })).status).toBe(304);
    await call("POST", `/courses/${id}/shared`, tokens.reader, expense());
    expect((await call("GET", `/courses/${id}`, tokens.reader, undefined, { "If-None-Match": '"1.0"' })).status).toBe(200);
    expect((await call("GET", `/courses/${id}`, tokens.reader, undefined, { "If-None-Match": '"1.1"' })).status).toBe(304);
    expect((await call("GET", `/courses/${id}`, tokens.reader, undefined, { "If-None-Match": '"1"' })).status).toBe(304);
  });

  it("refuses revoked people, bad documents and too many expenses", async () => {
    const { id, tokens } = await createSample();
    await call("PUT", `/courses/${id}`, tokens.owner, {
      document: sampleDocument([{ ShareId: 1, IsLeader: true }, { ShareId: 2, IsLeader: false }]), privateBlob: "eA",
    }, { "If-Match": '"1"' });
    expect((await call("POST", `/courses/${id}/shared`, tokens.other, expense())).status).toBe(401);
    expect((await call("POST", `/courses/${id}/shared`, tokens.reader, { document: { Id: "x" }, blob: "eA" })).status).toBe(400);
    expect((await call("POST", `/courses/${id}/shared`, tokens.reader, { document: { Id: crypto.randomUUID() } })).status).toBe(400);
    expect((await call("POST", `/courses/${id}/shared`, tokens.reader,
      { document: { Id: crypto.randomUUID(), Pad: "x".repeat(5000) }, blob: "eA" })).status).toBe(413);

    const rows = Array.from({ length: MAX_SHARED }, (_, i) =>
      env.DB.prepare("INSERT INTO shared_expenses (course_id, id, uid, author_id, doc, blob) VALUES (?, ?, ?, 2, '{}', 'eA')")
        .bind(id, i + 1, crypto.randomUUID()));
    await env.DB.batch(rows);
    expect((await call("POST", `/courses/${id}/shared`, tokens.reader, expense())).status).toBe(413);
  });

  it("deletes the shared expenses with their course", async () => {
    const { id, tokens } = await createSample();
    await call("POST", `/courses/${id}/shared`, tokens.reader, expense());
    await call("DELETE", `/courses/${id}`, tokens.owner);
    const left = await env.DB.prepare("SELECT COUNT(*) AS n FROM shared_expenses WHERE course_id = ?").bind(id).first<{ n: number }>();
    expect(left?.n).toBe(0);
  });
});

describe("validation", () => {
  it("refuses too many people, duplicate share numbers, and blobs that are not base64url", async () => {
    const hash = await sha256("o");
    const many = Array.from({ length: MAX_PEOPLE + 1 }, (_, i) => ({ ShareId: i + 1, IsLeader: false }));
    expect((await call("POST", "/courses", undefined, { document: sampleDocument(many), privateBlob: "eA", ownerTokenHash: hash })).status).toBe(413);
    expect((await call("POST", "/courses", undefined, {
      document: sampleDocument([{ ShareId: 1, IsLeader: true }, { ShareId: 1, IsLeader: false }]), privateBlob: "eA", ownerTokenHash: hash,
    })).status).toBe(400);
    expect((await call("POST", "/courses", undefined, { document: sampleDocument(), privateBlob: "not base64!", ownerTokenHash: hash })).status).toBe(400);
  });

  it("refuses a body over the size limit", async () => {
    const response = await call("POST", "/courses", undefined, {
      document: sampleDocument(), privateBlob: "a".repeat(300 * 1024), ownerTokenHash: await sha256("o"),
    });
    expect(response.status).toBe(413);
  });
});

describe("retention", () => {
  it("deletes the courses unchanged for 90 days, with their tokens, and keeps the others", async () => {
    const old = await createSample();
    const recent = await createSample();
    const now = Date.now();
    await call("POST", `/courses/${old.id}/shared`, old.tokens.reader,
      { document: { Id: crypto.randomUUID() }, blob: "eA" });
    await env.DB.prepare("UPDATE courses SET updated_at = ? WHERE id = ?").bind(now - RETENTION_MS - 1000, old.id).run();

    expect(await deleteExpired(env, now)).toBe(1);
    expect((await call("GET", `/courses/${old.id}`, old.tokens.owner)).status).toBe(401);
    expect((await call("GET", `/courses/${recent.id}`, recent.tokens.owner)).status).toBe(200);
    const left = await env.DB.prepare("SELECT COUNT(*) AS n FROM tokens WHERE course_id = ?").bind(old.id).first<{ n: number }>();
    expect(left?.n).toBe(0);
    const shared = await env.DB.prepare("SELECT COUNT(*) AS n FROM shared_expenses WHERE course_id = ?").bind(old.id).first<{ n: number }>();
    expect(shared?.n).toBe(0);
  });
});

describe("web", () => {
  it("serves the Android App Links file", async () => {
    const response = await SELF.fetch(`${BASE}/.well-known/assetlinks.json`);
    const [entry] = await response.json<any[]>();
    expect(entry.target.package_name).toBe("ch.dustag.cascostsallocation");
    expect(entry.relation).toContain("delegate_permission/common.handle_all_urls");
  });

  it("serves the link page in the browser's language, without leaking the fragment to the server", async () => {
    const response = await SELF.fetch(`${BASE}/j/123456`, { headers: { "Accept-Language": "de-CH,de;q=0.9" } });
    const html = await response.text();
    expect(response.headers.get("Content-Type")).toContain("text/html");
    expect(html).toContain("In Frais CAS öffnen");
    expect(html).toContain('"fraiscas://j/123456?" + location.hash.slice(1)');
  });

  it("answers 404 elsewhere", async () => {
    expect((await SELF.fetch(`${BASE}/nothing`)).status).toBe(404);
  });
});
