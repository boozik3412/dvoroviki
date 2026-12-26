ALTER TABLE dvoroviki_receipt.profiles
    ADD COLUMN activity_json jsonb NOT NULL DEFAULT '{}'::jsonb;

CREATE TABLE dvoroviki_receipt.activity_leases (
    lease_id uuid PRIMARY KEY,
    profile_id uuid NOT NULL REFERENCES dvoroviki_receipt.profiles(profile_id),
    device_id uuid NOT NULL,
    region_id text NOT NULL,
    profile_revision bigint NOT NULL CHECK (profile_revision >= 1),
    issued_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > issued_at),
    hero_ids uuid[] NOT NULL,
    active_hero_index integer NOT NULL CHECK (active_hero_index >= 0),
    rules_json jsonb NOT NULL,
    active_slot integer NULL CHECK (active_slot = 1),
    completed_event_id uuid NULL,
    UNIQUE (profile_id, active_slot),
    UNIQUE (device_id, active_slot)
);

CREATE TABLE dvoroviki_receipt.activity_receipts (
    receipt_id uuid PRIMARY KEY,
    profile_id uuid NOT NULL REFERENCES dvoroviki_receipt.profiles(profile_id),
    lease_id uuid NOT NULL UNIQUE REFERENCES dvoroviki_receipt.activity_leases(lease_id),
    event_id uuid NOT NULL,
    payload_hash text NOT NULL CHECK (length(payload_hash) = 64),
    receipt_json jsonb NOT NULL,
    state_revision bigint NOT NULL CHECK (state_revision >= 2),
    UNIQUE (profile_id, event_id)
);

CREATE TABLE dvoroviki_receipt.activity_outbox (
    receipt_id uuid PRIMARY KEY REFERENCES dvoroviki_receipt.activity_receipts(receipt_id),
    profile_id uuid NOT NULL REFERENCES dvoroviki_receipt.profiles(profile_id),
    created_at timestamptz NOT NULL
);
