-- E02 additive private state mirrors; old receipts/commands/schema001/002 remain immutable.
CREATE TABLE IF NOT EXISTS r1_expedition_sources(
  profile_id uuid NOT NULL, receipt_id uuid NOT NULL, lease_id uuid NOT NULL,
  weighted_delta bigint NOT NULL CHECK(weighted_delta>0), region_key text NOT NULL, mapped boolean NOT NULL,
  PRIMARY KEY(profile_id,receipt_id)
);
CREATE TABLE IF NOT EXISTS r1_expedition_nodes(
  profile_id uuid NOT NULL, node_id uuid NOT NULL, opened_at timestamptz NOT NULL,
  receipt_id uuid, choice_order integer CHECK(choice_order IN (1,2)),
  PRIMARY KEY(profile_id,node_id), UNIQUE(profile_id,receipt_id)
);
CREATE TABLE IF NOT EXISTS r1_inventory_items(
  profile_id uuid NOT NULL,item_id text NOT NULL CHECK(length(item_id) BETWEEN 1 AND 160),
  PRIMARY KEY(profile_id,item_id)
);
CREATE TABLE IF NOT EXISTS r1_decor_purchases(
  profile_id uuid NOT NULL,item_id text NOT NULL,receipt_id uuid NOT NULL,
  spent_sparks bigint NOT NULL CHECK(spent_sparks>=0),
  PRIMARY KEY(profile_id,item_id), UNIQUE(profile_id,receipt_id)
);
CREATE TABLE IF NOT EXISTS r1_hero_equipment(
  profile_id uuid NOT NULL,hero_id uuid NOT NULL,module_item_id text,talisman_item_id text,
  PRIMARY KEY(profile_id,hero_id)
);
CREATE TABLE IF NOT EXISTS r1_headquarters_decor(
  profile_id uuid NOT NULL,item_id text NOT NULL,placement text NOT NULL CHECK(placement IN ('floor','wall','shelf','ceiling')),
  PRIMARY KEY(profile_id,item_id)
);
