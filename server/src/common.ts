/**
 * Definitions shared by the Worker and its tests.
 *
 * Kept out of index.ts on purpose: the Workers runtime treats every export of the main module as an entry point and
 * refuses to start when one is a constant or a plain function.
 */

export interface Env {
  /** The D1 database (see migrations/). */
  DB: D1Database;
  /** SHA-256 fingerprints of the Android signing certificates allowed to open the links, comma-separated. */
  ANDROID_CERT_FINGERPRINTS: string;
}

/** Package name of the Android app, for the App Links file and the Play Store link. */
export const ANDROID_PACKAGE = "ch.dustag.cascostsallocation";

/** Largest accepted request body, in bytes. */
export const MAX_BODY = 256 * 1024;

/** Largest accepted shared document (JSON text), in characters. */
export const MAX_DOCUMENT = 64 * 1024;

/** Largest accepted encrypted blob, in characters. */
export const MAX_BLOB = 128 * 1024;

/** Most people in a course. */
export const MAX_PEOPLE = 100;

/** Most shared expenses in a course. */
export const MAX_SHARED = 200;

/** Largest accepted document of a shared expense (JSON text), in characters. */
export const MAX_SHARED_DOCUMENT = 4 * 1024;

/** Largest accepted encrypted label of a shared expense, in characters. */
export const MAX_SHARED_BLOB = 4 * 1024;

/** A course unchanged for this long is deleted by the daily clean-up (90 days, in ms). */
export const RETENTION_MS = 90 * 24 * 60 * 60 * 1000;

/**
 * Deletes the courses unchanged since before now − retention.
 * @param env The bindings.
 * @param now The current time, in ms.
 * @returns The number of deleted courses.
 */
export async function deleteExpired(env: Env, now: number): Promise<number> {
  const limit = now - RETENTION_MS;
  // Tokens and shared expenses first: D1 does not enforce foreign keys by default, so the cascade cannot be relied on.
  await env.DB.prepare("DELETE FROM tokens WHERE course_id IN (SELECT id FROM courses WHERE updated_at < ?)").bind(limit).run();
  await env.DB.prepare("DELETE FROM shared_expenses WHERE course_id IN (SELECT id FROM courses WHERE updated_at < ?)").bind(limit).run();
  const result = await env.DB.prepare("DELETE FROM courses WHERE updated_at < ?").bind(limit).run();
  return result.meta.changes ?? 0;
}

/**
 * Hashes a token.
 * @param text The token.
 * @returns Its SHA-256, lowercase hexadecimal (same as CourseCrypto.HashToken in the app).
 */
export async function sha256(text: string): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text));
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}
