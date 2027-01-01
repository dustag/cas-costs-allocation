/**
 * Frais CAS online mode: stores shared courses so that their members can see them on their own phone.
 *
 * The server never sees personal data. A course is stored as:
 * - a document of numbers, dates and random ids (people's roles, expenses' amounts);
 * - a private blob holding the texts (names, contacts, title...), encrypted on the phones with a key that travels only
 *   in the fragment of the sharing links, which browsers never send to the server;
 * - an editor blob holding the people's tokens, encrypted with a key that only the CdC links carry.
 *
 * Shared expenses (meals, café...) that any member can add are stored one row per expense, with the same split: a
 * document of numbers and an encrypted label. A participant may change or delete only the ones they added, a CdC all.
 *
 * Every request is authorised by a bearer token. Tokens are stored as SHA-256 hashes; each one belongs to a person
 * of the course (by share number), except the owner token of the phone that put the course online. The role is
 * computed from the current document at each request: a CdC (leader) is an editor, anyone else a reader.
 */

import {
  ANDROID_PACKAGE, deleteExpired, type Env, MAX_BLOB, MAX_BODY, MAX_DOCUMENT, MAX_PEOPLE, MAX_SHARED, MAX_SHARED_BLOB,
  MAX_SHARED_DOCUMENT, sha256,
} from "./common";

/** What a token allows. */
type Role = "owner" | "editor" | "reader";

/** A person of the shared document: only the fields the server needs. */
interface SharedPerson {
  ShareId?: number;
  IsLeader?: boolean;
}

/** The shared document: only the fields the server checks. */
interface SharedDocument {
  People?: SharedPerson[];
  Expenses?: unknown[];
}

/** A person's token, sent as a hash. */
interface TokenEntry {
  personId: number;
  tokenHash: string;
}

/** A row of the courses table. */
interface CourseRow {
  id: number;
  rev: number;
  doc: string;
  private_blob: string;
  editor_blob: string | null;
  owner_hash: string;
  updated_at: number;
  shared_rev: number;
}

/** A row of the shared_expenses table. */
interface SharedRow {
  id: number;
  uid: string;
  author_id: number | null;
  doc: string;
  blob: string;
}

/** Error with an HTTP status, turned into a JSON response. */
class HttpError extends Error {
  /**
   * @param status The HTTP status.
   * @param message A short English message for the logs and the app.
   */
  constructor(readonly status: number, message: string) {
    super(message);
  }
}

export default {
  /**
   * Handles an HTTP request.
   * @param request The request.
   * @param env The bindings.
   * @returns The response.
   */
  async fetch(request: Request, env: Env): Promise<Response> {
    try {
      return await route(request, env);
    } catch (e) {
      if (e instanceof HttpError) return json({ error: e.message }, e.status);
      console.error(e);
      return json({ error: "internal error" }, 500);
    }
  },

  /**
   * Daily clean-up: deletes the courses unchanged for longer than the retention period, with their tokens.
   * @param _controller The cron trigger (unused).
   * @param env The bindings.
   */
  async scheduled(_controller: ScheduledController, env: Env): Promise<void> {
    await deleteExpired(env, Date.now());
  },
} satisfies ExportedHandler<Env>;

/**
 * Dispatches a request to its handler.
 * @param request The request.
 * @param env The bindings.
 * @returns The response.
 */
async function route(request: Request, env: Env): Promise<Response> {
  const url = new URL(request.url);
  const path = url.pathname;
  const method = request.method;

  if (method === "GET" && path === "/.well-known/assetlinks.json") return assetLinks(env);
  const join = path.match(/^\/j\/(\d{1,16})$/);
  if (method === "GET" && join) return joinPage(request, join[1]);

  if (path === "/courses" && method === "POST") return createCourse(request, env);
  const course = path.match(/^\/courses\/(\d{1,16})$/);
  if (course) {
    const id = Number(course[1]);
    if (method === "GET") return getCourse(request, env, id);
    if (method === "PUT") return putCourse(request, env, id);
    if (method === "DELETE") return deleteCourse(request, env, id);
  }
  const tokens = path.match(/^\/courses\/(\d{1,16})\/tokens$/);
  if (tokens && method === "PUT") return putTokens(request, env, Number(tokens[1]));
  const shared = path.match(/^\/courses\/(\d{1,16})\/shared$/);
  if (shared && method === "POST") return addShared(request, env, Number(shared[1]));
  const sharedOne = path.match(/^\/courses\/(\d{1,16})\/shared\/(\d{1,6})$/);
  if (sharedOne) {
    if (method === "PUT") return putShared(request, env, Number(sharedOne[1]), Number(sharedOne[2]));
    if (method === "DELETE") return deleteShared(request, env, Number(sharedOne[1]), Number(sharedOne[2]));
  }

  throw new HttpError(404, "not found");
}

// ----- API -----

/**
 * Creates a shared course. Body: { document, privateBlob, editorBlob, ownerTokenHash, tokens: [{ personId, tokenHash }] }.
 * @param request The request.
 * @param env The bindings.
 * @returns 201 with { id, revision }.
 */
async function createCourse(request: Request, env: Env): Promise<Response> {
  const body = await readBody(request);
  const { doc, docText, privateBlob, editorBlob } = readCourse(body);
  const ownerHash = readHash(body.ownerTokenHash);
  const tokens = readTokens(body.tokens, doc);
  const now = Date.now();

  // The id is drawn here, never by the phones, and the primary key rejects a duplicate: draw again then.
  for (let attempt = 0; attempt < 3; attempt++) {
    const id = randomId();
    const insert = env.DB.prepare(
      "INSERT INTO courses (id, rev, doc, private_blob, editor_blob, owner_hash, updated_at) VALUES (?, 1, ?, ?, ?, ?, ?)",
    ).bind(id, docText, privateBlob, editorBlob, ownerHash, now);
    try {
      await env.DB.batch([insert, ...tokenInserts(env, id, tokens)]);
    } catch (e) {
      // Only a clash on the course id is worth another draw; any other error is a real failure.
      if (String(e).includes("courses.id") && attempt < 2) continue;
      throw e;
    }
    return json({ id, revision: 1 }, 201);
  }
  throw new HttpError(500, "could not draw a course id");
}

/**
 * Returns a course to a member. Answers 304 when the If-None-Match revisions are still current: "rev.sharedRev", or
 * "rev" alone from versions of the app that do not know the shared expenses.
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @returns { revision, sharedRevision, document, privateBlob, editorBlob (CdC only), role, personId, shared }.
 */
async function getCourse(request: Request, env: Env, id: number): Promise<Response> {
  const { row, role, personId } = await authorise(request, env, id);
  const etag = `"${row.rev}.${row.shared_rev}"`;
  const known = request.headers.get("If-None-Match");
  if (known === etag || known === `"${row.rev}"`) return new Response(null, { status: 304, headers: { ETag: etag } });
  return json(await courseBody(env, row, role, personId), 200, { ETag: etag });
}

/**
 * Replaces a course (CdC only). Requires If-Match with the revision the change is based on; answers 409 with the
 * current course when another CdC changed it in the meantime.
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @returns { revision } with the new revision.
 */
async function putCourse(request: Request, env: Env, id: number): Promise<Response> {
  const { row, role, personId } = await authorise(request, env, id);
  if (role === "reader") throw new HttpError(403, "only a CdC can change the course");
  const expected = request.headers.get("If-Match");
  if (!expected) throw new HttpError(428, "If-Match required");
  if (expected !== `"${row.rev}"`) return json(await courseBody(env, row, role, personId), 409, { ETag: `"${row.rev}"` });

  const body = await readBody(request);
  const { doc, docText, privateBlob, editorBlob } = readCourse(body);
  const rev = row.rev + 1;
  // "rev = ?" makes the update fail if another change slipped in between the read above and this write.
  const update = env.DB.prepare(
    "UPDATE courses SET rev = ?, doc = ?, private_blob = ?, editor_blob = ?, updated_at = ? WHERE id = ? AND rev = ?",
  ).bind(rev, docText, privateBlob, editorBlob ?? row.editor_blob, Date.now(), id, row.rev);
  const result = await update.run();
  if ((result.meta.changes ?? 0) === 0) throw new HttpError(409, "changed in the meantime");

  // People removed from the course lose their access at once.
  const ids = shareIds(doc);
  const placeholders = ids.map(() => "?").join(",");
  await env.DB.prepare(
    `DELETE FROM tokens WHERE course_id = ?${ids.length ? ` AND person_id NOT IN (${placeholders})` : ""}`,
  ).bind(id, ...ids).run();
  return json({ revision: rev }, 200, { ETag: `"${rev}"` });
}

/**
 * Adds or replaces people's tokens (CdC only): a new token for a person revokes the previous one.
 * Body: { tokens: [{ personId, tokenHash }] }.
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @returns 204.
 */
async function putTokens(request: Request, env: Env, id: number): Promise<Response> {
  const { row, role } = await authorise(request, env, id);
  if (role === "reader") throw new HttpError(403, "only a CdC can manage the links");
  const body = await readBody(request);
  const tokens = readTokens(body.tokens, JSON.parse(row.doc) as SharedDocument);
  const statements = tokens.map((t) =>
    env.DB.prepare("DELETE FROM tokens WHERE course_id = ? AND person_id = ?").bind(id, t.personId));
  await env.DB.batch([...statements, ...tokenInserts(env, id, tokens)]);
  return new Response(null, { status: 204 });
}

/**
 * Deletes a course and its tokens (owner only).
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @returns 204.
 */
async function deleteCourse(request: Request, env: Env, id: number): Promise<Response> {
  const { role } = await authorise(request, env, id);
  if (role !== "owner") throw new HttpError(403, "only the owner can delete the course");
  await env.DB.batch([
    env.DB.prepare("DELETE FROM tokens WHERE course_id = ?").bind(id),
    env.DB.prepare("DELETE FROM shared_expenses WHERE course_id = ?").bind(id),
    env.DB.prepare("DELETE FROM courses WHERE id = ?").bind(id),
  ]);
  return new Response(null, { status: 204 });
}

// ----- Shared expenses -----

/**
 * Adds a shared expense (any member). The server draws its number and records the caller as its author. Sending the
 * same expense again (same "Id" in the document, e.g. after a lost answer) returns the number it already has.
 * Body: { document, blob }.
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @returns 201 (or 200 when it already existed) with { id, sharedRevision }.
 */
async function addShared(request: Request, env: Env, id: number): Promise<Response> {
  const { row, personId } = await authorise(request, env, id);
  const { uid, docText, blob } = readShared(await readBody(request));

  const existing = await env.DB.prepare("SELECT id FROM shared_expenses WHERE course_id = ? AND uid = ?")
    .bind(id, uid).first<{ id: number }>();
  if (existing) return json({ id: existing.id, sharedRevision: row.shared_rev }, 200);
  const count = await env.DB.prepare("SELECT COUNT(*) AS n FROM shared_expenses WHERE course_id = ?").bind(id).first<{ n: number }>();
  if ((count?.n ?? 0) >= MAX_SHARED) throw new HttpError(413, "too many shared expenses");

  // The number is the highest + 1; two members adding at the same instant clash on the primary key: try again then.
  for (let attempt = 0; attempt < 3; attempt++) {
    try {
      const [, bump] = await env.DB.batch([
        env.DB.prepare(
          `INSERT INTO shared_expenses (course_id, id, uid, author_id, doc, blob)
           SELECT ?, COALESCE(MAX(id), 0) + 1, ?, ?, ?, ? FROM shared_expenses WHERE course_id = ?`,
        ).bind(id, uid, personId, docText, blob, id),
        bumpShared(env, id),
      ]);
      const added = await env.DB.prepare("SELECT id FROM shared_expenses WHERE course_id = ? AND uid = ?")
        .bind(id, uid).first<{ id: number }>();
      return json({ id: added!.id, sharedRevision: sharedRevision(bump) }, 201);
    } catch (e) {
      if (attempt < 2 && String(e).includes("UNIQUE")) continue;
      throw e;
    }
  }
  throw new HttpError(500, "could not number the shared expense");
}

/**
 * Replaces a shared expense: its author, or a CdC. The "Id" of the document cannot change. Body: { document, blob }.
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @param number The number of the shared expense.
 * @returns { sharedRevision }.
 */
async function putShared(request: Request, env: Env, id: number, number: number): Promise<Response> {
  const { role, personId } = await authorise(request, env, id);
  const row = await findShared(env, id, number);
  checkSharedRights(row, role, personId);
  const { uid, docText, blob } = readShared(await readBody(request));
  if (uid !== row.uid) throw new HttpError(400, "the Id of a shared expense cannot change");

  const [, bump] = await env.DB.batch([
    env.DB.prepare("UPDATE shared_expenses SET doc = ?, blob = ? WHERE course_id = ? AND id = ?").bind(docText, blob, id, number),
    bumpShared(env, id),
  ]);
  return json({ sharedRevision: sharedRevision(bump) });
}

/**
 * Deletes a shared expense: its author, or a CdC.
 * @param request The request.
 * @param env The bindings.
 * @param id The course id.
 * @param number The number of the shared expense.
 * @returns 204.
 */
async function deleteShared(request: Request, env: Env, id: number, number: number): Promise<Response> {
  const { role, personId } = await authorise(request, env, id);
  checkSharedRights(await findShared(env, id, number), role, personId);
  await env.DB.batch([
    env.DB.prepare("DELETE FROM shared_expenses WHERE course_id = ? AND id = ?").bind(id, number),
    bumpShared(env, id),
  ]);
  return new Response(null, { status: 204 });
}

/**
 * Finds a shared expense.
 * @param env The bindings.
 * @param id The course id.
 * @param number The number of the shared expense.
 * @returns The row; 404 when it does not exist (deleted in the meantime).
 */
async function findShared(env: Env, id: number, number: number): Promise<SharedRow> {
  const row = await env.DB.prepare("SELECT * FROM shared_expenses WHERE course_id = ? AND id = ?").bind(id, number).first<SharedRow>();
  if (!row) throw new HttpError(404, "no such shared expense");
  return row;
}

/**
 * Checks that the caller may change a shared expense: a CdC or the owner may change any, a participant only theirs.
 * @param row The shared expense.
 * @param role The role of the caller.
 * @param personId The caller's share number, or null for the owner.
 */
function checkSharedRights(row: SharedRow, role: Role, personId: number | null): void {
  if (role !== "reader") return;
  if (row.author_id === null || row.author_id !== personId) throw new HttpError(403, "only its author or a CdC can change it");
}

/**
 * Builds the statement that counts a change of the shared expenses: it bumps their revision (so that polling phones
 * see it) and the change time of the course (so that the retention counts from the last activity).
 * @param env The bindings.
 * @param id The course id.
 * @returns The UPDATE statement, returning the new revision.
 */
function bumpShared(env: Env, id: number): D1PreparedStatement {
  return env.DB.prepare("UPDATE courses SET shared_rev = shared_rev + 1, updated_at = ? WHERE id = ? RETURNING shared_rev")
    .bind(Date.now(), id);
}

/**
 * Reads the new revision from the result of {@link bumpShared}.
 * @param result The batch result of the UPDATE.
 * @returns The new revision of the shared expenses.
 */
function sharedRevision(result: D1Result): number {
  return (result.results[0] as { shared_rev: number }).shared_rev;
}

// ----- Authorisation -----

/**
 * Finds the course and the role of the bearer token.
 * @param request The request, with "Authorization: Bearer <token>".
 * @param env The bindings.
 * @param id The course id.
 * @returns The course row, the role and the person's share number (null for the owner).
 */
async function authorise(request: Request, env: Env, id: number): Promise<{ row: CourseRow; role: Role; personId: number | null }> {
  const header = request.headers.get("Authorization") ?? "";
  const token = header.startsWith("Bearer ") ? header.slice(7).trim() : "";
  if (!token) throw new HttpError(401, "missing token");
  const hash = await sha256(token);

  const row = await env.DB.prepare("SELECT * FROM courses WHERE id = ?").bind(id).first<CourseRow>();
  // Same answer for an unknown course and a wrong token: the response does not tell which ids exist.
  if (!row) throw new HttpError(401, "unknown course or token");
  if (hash === row.owner_hash) return { row, role: "owner", personId: null };

  const entry = await env.DB.prepare("SELECT person_id FROM tokens WHERE token_hash = ? AND course_id = ?")
    .bind(hash, id).first<{ person_id: number }>();
  if (!entry) throw new HttpError(401, "unknown course or token");
  const person = (JSON.parse(row.doc) as SharedDocument).People?.find((p) => p.ShareId === entry.person_id);
  if (!person) throw new HttpError(403, "no longer in the course");
  return { row, role: person.IsLeader ? "editor" : "reader", personId: entry.person_id };
}

/**
 * Builds the course body returned by GET and by a 409, with the shared expenses.
 * @param env The bindings.
 * @param row The course row.
 * @param role The role of the caller.
 * @param personId The caller's share number, or null.
 * @returns The JSON body.
 */
async function courseBody(env: Env, row: CourseRow, role: Role, personId: number | null): Promise<object> {
  const shared = await env.DB.prepare("SELECT id, author_id, doc, blob FROM shared_expenses WHERE course_id = ? ORDER BY id")
    .bind(row.id).all<SharedRow>();
  return {
    revision: row.rev,
    sharedRevision: row.shared_rev,
    shared: shared.results.map((s) => ({ id: s.id, author: s.author_id, document: JSON.parse(s.doc), blob: s.blob })),
    document: JSON.parse(row.doc),
    privateBlob: row.private_blob,
    // Readers could not decrypt it anyway: do not send it.
    editorBlob: role === "reader" ? null : row.editor_blob,
    role,
    personId,
  };
}

// ----- Validation -----

/**
 * Reads a JSON body, within the size limit.
 * @param request The request.
 * @returns The parsed object.
 */
async function readBody(request: Request): Promise<Record<string, unknown>> {
  const text = await request.text();
  if (text.length > MAX_BODY) throw new HttpError(413, "body too large");
  try {
    const value = JSON.parse(text);
    if (value && typeof value === "object" && !Array.isArray(value)) return value as Record<string, unknown>;
  } catch {
    // fall through
  }
  throw new HttpError(400, "invalid JSON body");
}

/**
 * Reads and checks the document and blobs of a course body.
 * @param body The request body.
 * @returns The parsed document, its text and the blobs.
 */
function readCourse(body: Record<string, unknown>): { doc: SharedDocument; docText: string; privateBlob: string; editorBlob: string | null } {
  const doc = body.document;
  if (!doc || typeof doc !== "object" || Array.isArray(doc)) throw new HttpError(400, "document required");
  const docText = JSON.stringify(doc);
  if (docText.length > MAX_DOCUMENT) throw new HttpError(413, "document too large");
  const people = (doc as SharedDocument).People;
  if (!Array.isArray(people)) throw new HttpError(400, "document.People required");
  if (people.length > MAX_PEOPLE) throw new HttpError(413, "too many people");
  const ids = people.map((p) => p?.ShareId);
  if (ids.some((i) => !Number.isInteger(i)) || new Set(ids).size !== ids.length)
    throw new HttpError(400, "every person needs a unique ShareId");

  const privateBlob = readBlob(body.privateBlob, true)!;
  const editorBlob = readBlob(body.editorBlob, false);
  return { doc: doc as SharedDocument, docText, privateBlob, editorBlob };
}

/**
 * Reads and checks the document and the encrypted label of a shared expense.
 * @param body The request body.
 * @returns The random id of the expense ("Id" of the document), the document text and the blob.
 */
function readShared(body: Record<string, unknown>): { uid: string; docText: string; blob: string } {
  const doc = body.document;
  if (!doc || typeof doc !== "object" || Array.isArray(doc)) throw new HttpError(400, "document required");
  const uid = (doc as { Id?: unknown }).Id;
  if (typeof uid !== "string" || !/^[0-9a-fA-F-]{32,36}$/.test(uid)) throw new HttpError(400, "document.Id must be a GUID");
  const docText = JSON.stringify(doc);
  if (docText.length > MAX_SHARED_DOCUMENT) throw new HttpError(413, "document too large");
  const blob = readBlob(body.blob, true)!;
  if (blob.length > MAX_SHARED_BLOB) throw new HttpError(413, "blob too large");
  return { uid: uid.toLowerCase(), docText, blob };
}

/**
 * Checks an encrypted blob: base64url text within the size limit.
 * @param value The value from the body.
 * @param required Whether the blob must be present.
 * @returns The blob, or null when absent and optional.
 */
function readBlob(value: unknown, required: boolean): string | null {
  if (value === undefined || value === null) {
    if (required) throw new HttpError(400, "blob required");
    return null;
  }
  if (typeof value !== "string" || !/^[A-Za-z0-9_-]+$/.test(value)) throw new HttpError(400, "blobs must be base64url");
  if (value.length > MAX_BLOB) throw new HttpError(413, "blob too large");
  return value;
}

/**
 * Checks a SHA-256 hash: 64 lowercase hexadecimal characters.
 * @param value The value from the body.
 * @returns The hash.
 */
function readHash(value: unknown): string {
  if (typeof value !== "string" || !/^[0-9a-f]{64}$/.test(value)) throw new HttpError(400, "invalid token hash");
  return value;
}

/**
 * Checks a list of people's tokens against the document.
 * @param value The value from the body.
 * @param doc The course document.
 * @returns The token entries.
 */
function readTokens(value: unknown, doc: SharedDocument): TokenEntry[] {
  if (value === undefined) return [];
  if (!Array.isArray(value) || value.length > MAX_PEOPLE) throw new HttpError(400, "tokens must be a list");
  const ids = new Set(shareIds(doc));
  return value.map((t) => {
    const personId = (t as TokenEntry)?.personId;
    if (!Number.isInteger(personId) || !ids.has(personId)) throw new HttpError(400, "token for an unknown person");
    return { personId, tokenHash: readHash((t as TokenEntry).tokenHash) };
  });
}

/**
 * Gets the share numbers of the people of a document.
 * @param doc The document.
 * @returns The share numbers.
 */
function shareIds(doc: SharedDocument): number[] {
  return (doc.People ?? []).map((p) => p.ShareId).filter((i): i is number => Number.isInteger(i));
}

/**
 * Builds the statements inserting people's tokens.
 * @param env The bindings.
 * @param id The course id.
 * @param tokens The tokens.
 * @returns One INSERT per token.
 */
function tokenInserts(env: Env, id: number, tokens: TokenEntry[]): D1PreparedStatement[] {
  return tokens.map((t) =>
    env.DB.prepare("INSERT INTO tokens (token_hash, course_id, person_id) VALUES (?, ?, ?)").bind(t.tokenHash, id, t.personId));
}

// ----- Web pages -----

/**
 * Serves the Android App Links file, which lets the app open the https links of this domain directly.
 * @param env The bindings.
 * @returns The assetlinks.json response.
 */
function assetLinks(env: Env): Response {
  const fingerprints = env.ANDROID_CERT_FINGERPRINTS.split(",").map((f) => f.trim()).filter(Boolean);
  return json([
    {
      relation: ["delegate_permission/common.handle_all_urls"],
      target: { namespace: "android_app", package_name: ANDROID_PACKAGE, sha256_cert_fingerprints: fingerprints },
    },
  ]);
}

/** Texts of the link page, by language. */
const PAGE_TEXTS = {
  fr: {
    title: "Course partagée – Frais CAS",
    heading: "Une course vous a été partagée",
    body: "Ouvrez-la dans l'app Frais CAS pour voir la course et son décompte.",
    open: "Ouvrir dans Frais CAS",
    install: "Installer Frais CAS depuis Google Play",
  },
  de: {
    title: "Geteilte Tour – Frais CAS",
    heading: "Eine Tour wurde mit Ihnen geteilt",
    body: "Öffnen Sie sie in der App Frais CAS, um die Tour und ihre Abrechnung zu sehen.",
    open: "In Frais CAS öffnen",
    install: "Frais CAS bei Google Play installieren",
  },
  it: {
    title: "Gita condivisa – Frais CAS",
    heading: "Una gita è stata condivisa con voi",
    body: "Apritela nell'app Frais CAS per vedere la gita e il suo conteggio.",
    open: "Apri in Frais CAS",
    install: "Installa Frais CAS da Google Play",
  },
} as const;

/**
 * Serves the page of a sharing link, shown when the app did not open the link itself (app not installed, or a
 * platform without verified links). The token and keys stay in the URL fragment, which the browser never sends: the
 * page script hands them to the app through its custom scheme, on the device only.
 * @param request The request (for the preferred language).
 * @param id The course id from the path.
 * @returns The HTML page.
 */
function joinPage(request: Request, id: string): Response {
  const accept = (request.headers.get("Accept-Language") ?? "").toLowerCase();
  const lang = (["fr", "de", "it"] as const).find((l) => accept.startsWith(l)) ?? (accept.includes("de") ? "de" : accept.includes("it") ? "it" : "fr");
  const t = PAGE_TEXTS[lang];
  const store = `https://play.google.com/store/apps/details?id=${ANDROID_PACKAGE}`;
  const html = `<!DOCTYPE html>
<html lang="${lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<meta name="referrer" content="no-referrer">
<title>${t.title}</title>
<style>
body{font-family:system-ui,sans-serif;margin:0;background:#f4f4f4;color:#222}
header{background:#e30613;color:#fff;padding:20px 24px;font-size:20px;font-weight:600}
main{padding:24px;max-width:480px;margin:auto}
a.button{display:block;text-align:center;padding:14px;margin:16px 0;border-radius:3px;text-decoration:none;font-weight:600}
.primary{background:#e30613;color:#fff}.secondary{border:1px solid #e30613;color:#e30613}
</style>
</head>
<body>
<header>Frais CAS</header>
<main>
<h1>${t.heading}</h1>
<p>${t.body}</p>
<a id="open" class="button primary" href="#">${t.open}</a>
<a class="button secondary" href="${store}">${t.install}</a>
</main>
<script>
// The fragment (token and keys) is read here and passed to the app on this device only.
document.getElementById("open").href = "fraiscas://j/${id}?" + location.hash.slice(1);
</script>
</body>
</html>`;
  return new Response(html, {
    headers: {
      "Content-Type": "text/html; charset=utf-8",
      "Cache-Control": "no-store",
      "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'",
    },
  });
}

// ----- Helpers -----

/**
 * Builds a JSON response.
 * @param value The body.
 * @param status The HTTP status (200 by default).
 * @param headers Extra headers.
 * @returns The response.
 */
function json(value: unknown, status = 200, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(value), {
    status,
    headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store", ...headers },
  });
}

/**
 * Draws a random course id: a positive integer below 2^53, so that it stays exact as a JSON and JavaScript number.
 * @returns The id.
 */
function randomId(): number {
  const words = crypto.getRandomValues(new Uint32Array(2));
  // 21 high bits + 32 low bits = 53 bits; never 0.
  return ((words[0] & 0x1fffff) * 2 ** 32 + words[1]) || 1;
}
