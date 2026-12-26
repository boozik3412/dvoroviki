CREATE SCHEMA dvoroviki_receipt;

CREATE TABLE dvoroviki_receipt.schema_version (
    singleton boolean PRIMARY KEY DEFAULT TRUE CHECK (singleton),
    version integer NOT NULL CHECK (version > 0),
    fixture_marker uuid NOT NULL,
    applied_at timestamptz NOT NULL
);

CREATE TABLE dvoroviki_receipt.profiles (
    profile_id uuid PRIMARY KEY,
    revision bigint NOT NULL CHECK (revision >= 1),
    state_json jsonb NOT NULL
);

CREATE TABLE dvoroviki_receipt.tickets (
    ticket_id uuid PRIMARY KEY,
    profile_id uuid NOT NULL REFERENCES dvoroviki_receipt.profiles(profile_id),
    kind text NOT NULL,
    content_id text NOT NULL,
    content_version text NOT NULL,
    balance_version text NOT NULL,
    day_key date NOT NULL,
    issued_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > issued_at),
    hero_ids uuid[] NOT NULL,
    active_hero_index integer NOT NULL CHECK (active_hero_index >= 0),
    rules_json jsonb NOT NULL,
    puzzle_json jsonb NOT NULL,
    completed_event_id uuid NULL
);

CREATE TABLE dvoroviki_receipt.receipts (
    receipt_id uuid PRIMARY KEY,
    profile_id uuid NOT NULL REFERENCES dvoroviki_receipt.profiles(profile_id),
    ticket_id uuid NOT NULL UNIQUE REFERENCES dvoroviki_receipt.tickets(ticket_id),
    event_id uuid NOT NULL,
    payload_hash text NOT NULL CHECK (length(payload_hash) = 64),
    receipt_json jsonb NOT NULL,
    state_revision bigint NOT NULL CHECK (state_revision >= 2),
    UNIQUE (profile_id, event_id)
);

CREATE TABLE dvoroviki_receipt.outbox (
    receipt_id uuid PRIMARY KEY REFERENCES dvoroviki_receipt.receipts(receipt_id),
    profile_id uuid NOT NULL REFERENCES dvoroviki_receipt.profiles(profile_id),
    created_at timestamptz NOT NULL
);
