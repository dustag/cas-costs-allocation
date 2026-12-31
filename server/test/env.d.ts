// Bindings seen by the tests: the Worker's own plus the migrations passed by vitest.config.ts.
declare namespace Cloudflare {
  interface Env {
    DB: D1Database;
    ANDROID_CERT_FINGERPRINTS: string;
    TEST_MIGRATIONS: import("cloudflare:test").D1Migration[];
  }
}
