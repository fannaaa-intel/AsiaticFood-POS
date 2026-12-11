-- =====================================================================
-- Asiatic Food POS  -  database schema (pos_db)
-- Source: plan.md section 5.  Target: XAMPP MySQL / MariaDB 10.4+.
--
-- How to run: phpMyAdmin > Import > choose this file > Go
--             (or paste it into the SQL tab). Then run pos_db_seed.sql.
--
-- WARNING: re-running this script DROPS and recreates every POS table,
--          so all POS data is lost. Use it for setup only.
-- =====================================================================

CREATE DATABASE IF NOT EXISTS pos_db
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE pos_db;

SET FOREIGN_KEY_CHECKS = 0;
DROP TABLE IF EXISTS voids;
DROP TABLE IF EXISTS payments;
DROP TABLE IF EXISTS discount_details;
DROP TABLE IF EXISTS sale_items;
DROP TABLE IF EXISTS sales;
DROP TABLE IF EXISTS day_closes;
DROP TABLE IF EXISTS products;
DROP TABLE IF EXISTS categories;
DROP TABLE IF EXISTS settings;
DROP TABLE IF EXISTS users;
SET FOREIGN_KEY_CHECKS = 1;

-- ---------------------------------------------------------------------
-- users: admins and cashiers. Passwords are SHA-256 + per-user salt
-- (see src/AsiaticPOS/Services/AuthService.vb).
-- ---------------------------------------------------------------------
CREATE TABLE users (
  user_id        INT          NOT NULL AUTO_INCREMENT,
  full_name      VARCHAR(100) NOT NULL,
  username       VARCHAR(50)  NOT NULL,
  password_hash  VARCHAR(255) NOT NULL,
  password_salt  VARCHAR(64)  NOT NULL,
  role           ENUM('admin','cashier') NOT NULL,
  is_active      TINYINT(1)   NOT NULL DEFAULT 1,
  created_at     DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (user_id),
  UNIQUE KEY uq_users_username (username),
  KEY ix_users_role_active (role, is_active)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- categories / products: owned by POS until the modules are merged.
-- Products are never hard-deleted once used in a sale (is_active = 0).
-- ---------------------------------------------------------------------
CREATE TABLE categories (
  category_id  INT         NOT NULL AUTO_INCREMENT,
  name         VARCHAR(60) NOT NULL,
  is_active    TINYINT(1)  NOT NULL DEFAULT 1,
  PRIMARY KEY (category_id),
  UNIQUE KEY uq_categories_name (name)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE products (
  product_id       INT           NOT NULL AUTO_INCREMENT,
  category_id      INT           NOT NULL,
  name             VARCHAR(120)  NOT NULL,
  unit             VARCHAR(40)   NOT NULL DEFAULT 'pc',
  price            DECIMAL(12,2) NOT NULL,
  stock_qty        INT           NOT NULL DEFAULT 0,
  low_stock_level  INT           NOT NULL DEFAULT 10,
  is_vatable       TINYINT(1)    NOT NULL DEFAULT 1,
  image_path       VARCHAR(255)  NULL,
  is_active        TINYINT(1)    NOT NULL DEFAULT 1,
  PRIMARY KEY (product_id),
  KEY ix_products_category (category_id),
  KEY ix_products_name (name),
  KEY ix_products_active_category (is_active, category_id),
  CONSTRAINT fk_products_category FOREIGN KEY (category_id)
    REFERENCES categories (category_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT ck_products_price     CHECK (price >= 0),
  CONSTRAINT ck_products_stock     CHECK (stock_qty >= 0),
  CONSTRAINT ck_products_low_stock CHECK (low_stock_level >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- day_closes: one Z reading per business date (admin only).
-- Created before sales because sales.day_close_id points here.
-- ---------------------------------------------------------------------
CREATE TABLE day_closes (
  day_close_id       INT           NOT NULL AUTO_INCREMENT,
  business_date      DATE          NOT NULL,
  closed_by          INT           NOT NULL,
  closed_at          DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
  gross_sales        DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  total_discounts    DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  total_vat          DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  void_count         INT           NOT NULL DEFAULT 0,
  void_total         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  net_sales          DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  cash_total         DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  gcash_total        DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  transaction_count  INT           NOT NULL DEFAULT 0,
  first_receipt      VARCHAR(20)   NULL,
  last_receipt       VARCHAR(20)   NULL,
  PRIMARY KEY (day_close_id),
  UNIQUE KEY uq_day_closes_business_date (business_date),
  KEY ix_day_closes_closed_by (closed_by),
  CONSTRAINT fk_day_closes_closed_by FOREIGN KEY (closed_by)
    REFERENCES users (user_id) ON UPDATE CASCADE ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- sales: one row per transaction.
-- receipt_no is NULL while status = 'held' (no number until paid);
-- once assigned it is never reused or deleted, even when voided.
-- ---------------------------------------------------------------------
CREATE TABLE sales (
  sale_id           INT           NOT NULL AUTO_INCREMENT,
  receipt_no        VARCHAR(20)   NULL,
  user_id           INT           NOT NULL,
  sale_date         DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
  subtotal          DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  discount_type     ENUM('none','senior','pwd','manual') NOT NULL DEFAULT 'none',
  discount_amount   DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  vatable_sales     DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  vat_amount        DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  vat_exempt_sales  DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  total             DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  status            ENUM('completed','held','voided') NOT NULL DEFAULT 'completed',
  day_close_id      INT           NULL,
  PRIMARY KEY (sale_id),
  UNIQUE KEY uq_sales_receipt_no (receipt_no),
  KEY ix_sales_sale_date (sale_date),
  KEY ix_sales_status_date (status, sale_date),
  KEY ix_sales_user_date (user_id, sale_date),
  KEY ix_sales_day_close (day_close_id),
  CONSTRAINT fk_sales_user FOREIGN KEY (user_id)
    REFERENCES users (user_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT fk_sales_day_close FOREIGN KEY (day_close_id)
    REFERENCES day_closes (day_close_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT ck_sales_amounts CHECK (
    subtotal >= 0 AND discount_amount >= 0 AND vatable_sales >= 0 AND
    vat_amount >= 0 AND vat_exempt_sales >= 0 AND total >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- sale_items: product_name and price are SNAPSHOTS so old receipts
-- stay correct after a product is renamed or repriced.
-- ---------------------------------------------------------------------
CREATE TABLE sale_items (
  sale_item_id  INT           NOT NULL AUTO_INCREMENT,
  sale_id       INT           NOT NULL,
  product_id    INT           NOT NULL,
  product_name  VARCHAR(120)  NOT NULL,
  price         DECIMAL(12,2) NOT NULL,
  qty           INT           NOT NULL,
  line_total    DECIMAL(12,2) NOT NULL,
  PRIMARY KEY (sale_item_id),
  KEY ix_sale_items_sale (sale_id),
  KEY ix_sale_items_product (product_id),
  CONSTRAINT fk_sale_items_sale FOREIGN KEY (sale_id)
    REFERENCES sales (sale_id) ON UPDATE CASCADE ON DELETE CASCADE,
  CONSTRAINT fk_sale_items_product FOREIGN KEY (product_id)
    REFERENCES products (product_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT ck_sale_items_values CHECK (price >= 0 AND qty > 0 AND line_total >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- discount_details: senior citizen / PWD ID, printed on the receipt.
-- ---------------------------------------------------------------------
CREATE TABLE discount_details (
  sale_id        INT          NOT NULL,
  id_number      VARCHAR(50)  NOT NULL,
  customer_name  VARCHAR(100) NOT NULL,
  PRIMARY KEY (sale_id),
  CONSTRAINT fk_discount_details_sale FOREIGN KEY (sale_id)
    REFERENCES sales (sale_id) ON UPDATE CASCADE ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- payments: cash or GCash (GCash requires reference_no, checked in app).
-- ---------------------------------------------------------------------
CREATE TABLE payments (
  payment_id       INT           NOT NULL AUTO_INCREMENT,
  sale_id          INT           NOT NULL,
  method           ENUM('cash','gcash') NOT NULL,
  amount_tendered  DECIMAL(12,2) NOT NULL,
  change_amount    DECIMAL(12,2) NOT NULL DEFAULT 0.00,
  reference_no     VARCHAR(50)   NULL,
  PRIMARY KEY (payment_id),
  KEY ix_payments_sale (sale_id),
  KEY ix_payments_method (method),
  CONSTRAINT fk_payments_sale FOREIGN KEY (sale_id)
    REFERENCES sales (sale_id) ON UPDATE CASCADE ON DELETE CASCADE,
  CONSTRAINT ck_payments_amounts CHECK (amount_tendered >= 0 AND change_amount >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- voids: full voids only, one per sale, always admin-approved.
-- ---------------------------------------------------------------------
CREATE TABLE voids (
  void_id       INT          NOT NULL AUTO_INCREMENT,
  sale_id       INT          NOT NULL,
  reason        VARCHAR(60)  NOT NULL,
  notes         VARCHAR(255) NULL,
  requested_by  INT          NOT NULL,
  approved_by   INT          NOT NULL,
  voided_at     DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (void_id),
  UNIQUE KEY uq_voids_sale (sale_id),
  KEY ix_voids_voided_at (voided_at),
  KEY ix_voids_requested_by (requested_by),
  KEY ix_voids_approved_by (approved_by),
  CONSTRAINT fk_voids_sale FOREIGN KEY (sale_id)
    REFERENCES sales (sale_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT fk_voids_requested_by FOREIGN KEY (requested_by)
    REFERENCES users (user_id) ON UPDATE CASCADE ON DELETE RESTRICT,
  CONSTRAINT fk_voids_approved_by FOREIGN KEY (approved_by)
    REFERENCES users (user_id) ON UPDATE CASCADE ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ---------------------------------------------------------------------
-- settings: key/value store (business info, VAT, receipt options).
-- ---------------------------------------------------------------------
CREATE TABLE settings (
  setting_key    VARCHAR(50)  NOT NULL,
  setting_value  VARCHAR(255) NULL,
  PRIMARY KEY (setting_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
