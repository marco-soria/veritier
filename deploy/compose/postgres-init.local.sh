#!/usr/bin/env bash
# The VeriTier part of the platform's bootstrap.sql (marcosoria-infra), so the smoke migrates with the rights the api
# has on the VPS. Runs once, as the superuser, when the local PostgreSQL container starts empty.
set -e

psql --set ON_ERROR_STOP=1 --username postgres --dbname postgres --set "password=$POSTGRES_PASSWORD" <<'SQL'
CREATE ROLE veritier WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'password';
CREATE DATABASE veritier OWNER veritier;
REVOKE CONNECT, TEMPORARY ON DATABASE veritier FROM PUBLIC;
\connect veritier
REVOKE ALL ON SCHEMA public FROM PUBLIC;
SQL
