BEGIN READ ONLY;
SET LOCAL statement_timeout='15s';
WITH metadata AS (
SELECT 'public.platform_access' name,count(*) row_count,encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex') sha256 FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM public.platform_access t) q
UNION ALL
SELECT 'public.platform_accounts' name,count(*) row_count,encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex') sha256 FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM public.platform_accounts t) q
UNION ALL
SELECT 'public.platform_leases' name,count(*) row_count,encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex') sha256 FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM public.platform_leases t) q
UNION ALL
SELECT 'public.platform_snapshots' name,count(*) row_count,encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex') sha256 FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM public.platform_snapshots t) q
UNION ALL
SELECT 'public.platform_world_heartbeats' name,count(*) row_count,encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex') sha256 FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM public.platform_world_heartbeats t) q
)
SELECT jsonb_build_object('adapter','linked-after-r2-fixed-readonly-v1','database',current_database(),'purpose',(SELECT purpose FROM devgame_s3_qa.isolation WHERE singleton),'kind',(SELECT database_kind FROM devgame_s3_qa.isolation WHERE singleton),'startup_readonly',current_setting('default_transaction_read_only'),'transaction_readonly',current_setting('transaction_read_only'),'run_id',(SELECT replace(run_id::text,'-','') FROM devgame_s3_qa.isolation WHERE singleton),'server_id',(SELECT server_id::text FROM devgame_s3_qa.isolation WHERE singleton),'tables',(SELECT jsonb_object_agg(name,jsonb_build_object('rows',row_count,'sha256',sha256)) FROM metadata),'table_names',(SELECT jsonb_agg(schemaname||'.'||tablename ORDER BY schemaname,tablename) FROM pg_tables WHERE schemaname IN ('public','devgame_world')));
ROLLBACK;
