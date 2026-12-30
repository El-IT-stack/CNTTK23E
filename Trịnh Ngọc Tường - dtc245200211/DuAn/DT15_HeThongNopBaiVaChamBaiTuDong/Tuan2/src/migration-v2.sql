-- Migration cộng thêm, chạy lặp an toàn trên dữ liệu của PR cũ.
ALTER TABLE assignments ADD COLUMN IF NOT EXISTS is_open BOOLEAN NOT NULL DEFAULT true;
CREATE TABLE IF NOT EXISTS activity_events (
  event_id UUID NOT NULL, sink TEXT NOT NULL, submission_id UUID NOT NULL REFERENCES submissions(id),
  payload JSONB NOT NULL, received_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY(event_id,sink)
);
