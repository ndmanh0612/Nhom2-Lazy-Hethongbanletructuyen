-- ==============================================================================
-- PhoneStore — Tạo role DB riêng cho từng module (Nguyên tắc quyền tối thiểu)
-- File này chạy tự động khi PostgreSQL khởi tạo lần đầu (/docker-entrypoint-initdb.d)
-- Hoặc chạy thủ công trên DB đã có sẵn sau khi migration đã tạo đủ các schema.
-- Lưu ý: Đổi mật khẩu mặc định bên dưới trước khi dùng trên môi trường thật!
-- ==============================================================================

REVOKE CREATE ON SCHEMA public FROM PUBLIC;

DO $$
DECLARE
    rec RECORD;
BEGIN
    FOR rec IN
        SELECT * FROM (VALUES
            ('identity_svc',  'identity',  'change_me_identity_pwd'),
            ('catalog_svc',   'catalog',   'change_me_catalog_pwd'),
            ('cart_svc',      'cart',      'change_me_cart_pwd'),
            ('ordering_svc',  'ordering',  'change_me_ordering_pwd'),
            ('inventory_svc', 'inventory', 'change_me_inventory_pwd')
        ) AS t(role_name, schema_name, pwd)
    LOOP
        IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = rec.role_name) THEN
            EXECUTE format('CREATE ROLE %I LOGIN PASSWORD %L', rec.role_name, rec.pwd);
        END IF;

        IF EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = rec.schema_name) THEN
            EXECUTE format('GRANT USAGE ON SCHEMA %I TO %I', rec.schema_name, rec.role_name);
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO %I', rec.schema_name, rec.role_name);
            EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO %I', rec.schema_name, rec.role_name);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', rec.schema_name, rec.role_name);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO %I', rec.schema_name, rec.role_name);
        END IF;
    END LOOP;
END $$;
