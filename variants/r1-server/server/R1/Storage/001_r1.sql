-- Additive R1-only schema. Application refuses databases outside the owned fixture namespace.
CREATE TABLE IF NOT EXISTS r1_metadata (
    id integer PRIMARY KEY CHECK (id = 1),
    namespace text NOT NULL,
    schema_version integer NOT NULL
);
CREATE TABLE IF NOT EXISTS r1_state (
    id integer PRIMARY KEY CHECK (id = 1),
    storage_revision bigint NOT NULL CHECK (storage_revision >= 0),
    body jsonb NOT NULL
);
CREATE TABLE IF NOT EXISTS r1_commands (
    subject_id uuid NOT NULL,
    command_id uuid NOT NULL,
    payload_hash text NOT NULL,
    response jsonb NOT NULL,
    PRIMARY KEY (subject_id, command_id)
);
CREATE TABLE IF NOT EXISTS r1_receipts (
    receipt_id uuid PRIMARY KEY,
    profile_id uuid NOT NULL,
    event_id uuid NOT NULL,
    source_key text NOT NULL,
    body jsonb NOT NULL,
    UNIQUE (profile_id, event_id),
    UNIQUE (profile_id, source_key)
);
CREATE TABLE IF NOT EXISTS r1_outbox (
    sequence bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    receipt_id uuid NOT NULL UNIQUE REFERENCES r1_receipts(receipt_id),
    profile_id uuid NOT NULL,
    acked boolean NOT NULL DEFAULT false,
    body jsonb NOT NULL
);
CREATE INDEX IF NOT EXISTS r1_outbox_pending_profile_idx ON r1_outbox(profile_id, sequence) WHERE NOT acked;
CREATE TABLE IF NOT EXISTS r1_tombstones (
    kind text NOT NULL,
    subject text NOT NULL,
    erased_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (kind, subject)
);
