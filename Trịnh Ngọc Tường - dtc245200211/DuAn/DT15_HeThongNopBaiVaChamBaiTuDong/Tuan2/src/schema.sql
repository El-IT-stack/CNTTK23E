CREATE TABLE users (
  id UUID PRIMARY KEY, username TEXT UNIQUE NOT NULL, full_name TEXT NOT NULL,
  student_code TEXT UNIQUE NOT NULL, role TEXT NOT NULL CHECK(role IN ('STUDENT','TEACHER')),
  password_hash TEXT NOT NULL
);
CREATE TABLE assignments (
  id UUID PRIMARY KEY, week_no INTEGER UNIQUE NOT NULL, title TEXT NOT NULL,
  description TEXT NOT NULL, time_limit_ms INTEGER NOT NULL DEFAULT 2000,
  is_open BOOLEAN NOT NULL DEFAULT true
);
CREATE TABLE testcases (
  id UUID PRIMARY KEY, assignment_id UUID NOT NULL REFERENCES assignments(id),
  input_data TEXT NOT NULL, expected_output TEXT NOT NULL, score_weight NUMERIC NOT NULL,
  is_hidden BOOLEAN NOT NULL DEFAULT false
);
CREATE TABLE submissions (
  id UUID PRIMARY KEY, assignment_id UUID NOT NULL REFERENCES assignments(id),
  user_id UUID NOT NULL REFERENCES users(id), language TEXT NOT NULL, source_code TEXT NOT NULL,
  status TEXT NOT NULL DEFAULT 'PENDING', verdict TEXT NOT NULL DEFAULT 'WAITING',
  total_score NUMERIC NOT NULL DEFAULT 0, max_score NUMERIC NOT NULL DEFAULT 10,
  created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE TABLE submission_details (
  submission_id UUID NOT NULL REFERENCES submissions(id), testcase_id UUID NOT NULL REFERENCES testcases(id),
  status TEXT NOT NULL, actual_output TEXT NOT NULL, execution_time_ms INTEGER NOT NULL,
  PRIMARY KEY(submission_id,testcase_id)
);
CREATE TABLE outbox (
  id UUID PRIMARY KEY, submission_id UUID NOT NULL REFERENCES submissions(id),
  published_at TIMESTAMPTZ
);
CREATE INDEX submission_user ON submissions(user_id);
CREATE INDEX submission_assignment ON submissions(assignment_id);
CREATE INDEX outbox_pending ON outbox(published_at);
CREATE TABLE activity_events (
  event_id UUID NOT NULL, sink TEXT NOT NULL, submission_id UUID NOT NULL REFERENCES submissions(id),
  payload JSONB NOT NULL, received_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY(event_id,sink)
);
