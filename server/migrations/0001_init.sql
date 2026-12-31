-- Shared courses of the Frais CAS online mode.
-- The server stores no personal data: "doc" holds numbers, dates and random ids only; names, contacts and texts are
-- in "private_blob", encrypted on the phones with a key the server never receives. Tokens are stored as SHA-256 hashes.

CREATE TABLE courses (
  id INTEGER PRIMARY KEY,          -- random 53-bit id drawn by the server (unique thanks to the primary key)
  rev INTEGER NOT NULL,            -- revision, +1 at every change (optimistic concurrency, ETag)
  doc TEXT NOT NULL,               -- shared document (JSON): dates, parameters, people's roles, expenses' numbers
  private_blob TEXT NOT NULL,      -- encrypted texts (names, contacts, title...), readable by every member
  editor_blob TEXT,                -- encrypted people's tokens, readable by the CdC only
  owner_hash TEXT NOT NULL,        -- SHA-256 of the owner's token (the phone that put the course online)
  updated_at INTEGER NOT NULL      -- last change, ms since the epoch (deleted after 180 days without change)
);

CREATE TABLE tokens (
  course_id INTEGER NOT NULL REFERENCES courses(id) ON DELETE CASCADE,
  token_hash TEXT NOT NULL,        -- SHA-256 of a person's access token (the token itself is never stored)
  person_id INTEGER NOT NULL,      -- the person's share number in the course
  PRIMARY KEY (course_id, token_hash)
);

CREATE INDEX tokens_person ON tokens(course_id, person_id);
CREATE INDEX courses_updated ON courses(updated_at);
