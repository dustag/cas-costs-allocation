-- Shared expenses (meals, café...) that any member of a course can add, stored one row per expense so that a
-- participant can write their own without touching the rest of the course. Same rule as the courses: "doc" holds
-- numbers, dates and random ids only; the label is in "blob", encrypted on the phones with the key of the course.

ALTER TABLE courses ADD COLUMN shared_rev INTEGER NOT NULL DEFAULT 0; -- +1 at every change of a shared expense

CREATE TABLE shared_expenses (
  course_id INTEGER NOT NULL REFERENCES courses(id) ON DELETE CASCADE,
  id INTEGER NOT NULL,             -- number of the expense in the course (1, 2, 3...), drawn by the server
  uid TEXT NOT NULL,               -- random id drawn by the phone ("Id" of the document): makes a repeated add harmless
  author_id INTEGER,               -- share number of the person who added it; NULL for the owner of the course
  doc TEXT NOT NULL,               -- shared document (JSON): amount, payer, people, date
  blob TEXT NOT NULL,              -- encrypted label
  PRIMARY KEY (course_id, id),
  UNIQUE (course_id, uid)
);
