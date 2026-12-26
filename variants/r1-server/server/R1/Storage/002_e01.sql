-- Additive E01 extension. Never rewrites old receipts/commands or truncates a table.
CREATE TABLE IF NOT EXISTS r1_rule_versions (
    version text PRIMARY KEY,
    owner_pin text NOT NULL,
    content_hash text NOT NULL,
    body jsonb NOT NULL
);
CREATE TABLE IF NOT EXISTS r1_scores_v2 (
    profile_id uuid NOT NULL,
    community_id uuid NOT NULL,
    category text NOT NULL CHECK(category IN ('chalk','automatics','varezhka','adventure')),
    season text NOT NULL,
    source_key text NOT NULL,
    source_day date NOT NULL,
    accepted_at timestamptz NOT NULL,
    points bigint NOT NULL CHECK(points>=0),
    policy_version text NOT NULL REFERENCES r1_rule_versions(version),
    PRIMARY KEY(profile_id,community_id,category,season,source_key)
);
CREATE INDEX IF NOT EXISTS r1_scores_v2_publication ON r1_scores_v2(community_id,category,season,accepted_at,source_day);
