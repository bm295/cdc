USE inventory;

CREATE TABLE IF NOT EXISTS customers_replica (
  id INT PRIMARY KEY,
  first_name VARCHAR(255) NOT NULL,
  last_name VARCHAR(255) NOT NULL,
  email VARCHAR(255) NOT NULL
);

CREATE TABLE IF NOT EXISTS customers_projection_checkpoint (
  entity_key VARCHAR(32) PRIMARY KEY,
  binlog_prefix VARCHAR(255) NULL,
  file_number BIGINT NOT NULL DEFAULT 0,
  log_offset BIGINT NOT NULL DEFAULT 0,
  row_number BIGINT NOT NULL DEFAULT 0
) ENGINE=InnoDB;
INSERT IGNORE INTO customers_projection_checkpoint (entity_key) VALUES ('table');
