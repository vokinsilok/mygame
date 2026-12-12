BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL statement_timeout='5000ms';
WITH
old_need(id) AS (SELECT unnest(@OLD_MISSING@::uuid[])),
probe(id) AS (SELECT unnest(@PROBE_IDS@::uuid[])),
h AS MATERIALIZED (
 SELECT e.*,d.j
 FROM devgame_world.entities e
 CROSS JOIN LATERAL (SELECT convert_from(e.payload,'UTF8')::jsonb j)d
 WHERE e.server_id=@SERVER@::uuid AND e.kind='s3-history-operations'
   AND cardinality(@OLD_MISSING@::uuid[])>0
   AND (d.j->'rows') ?| @OLD_MISSING_TEXT@::text[]
 LIMIT 16385
),
t AS MATERIALIZED (
 SELECT e.*,d.j,o.character_id AS primary_actor,o.version AS primary_version,
        octet_length(o.fingerprint) AS fingerprint_bytes,octet_length(o.world_receipt) AS receipt_bytes,
        o.committed_at,(o.committed_at>@BEFORE_AT@::timestamptz AND o.committed_at<=@AFTER_AT@::timestamptz) AS is_new
 FROM devgame_world.entities e
 CROSS JOIN LATERAL (SELECT convert_from(e.payload,'UTF8')::jsonb j)d
 LEFT JOIN devgame_world.operations o ON o.server_id=e.server_id AND o.operation_id=(d.j->>'OperationId')::uuid
 WHERE e.server_id=@SERVER@::uuid AND e.kind='s3-event-receipt' AND (d.j->'Event'->>'Kind')::int=6
   AND ((o.committed_at>@BEFORE_AT@::timestamptz AND o.committed_at<=@AFTER_AT@::timestamptz)
        OR substring(encode(sha256(convert_to('devgame-s1-inventory-v2:'||(d.j->>'OperationId')||':progress','UTF8')),'hex'),1,32)=ANY(@PROBE_LE_HEX@::text[]))
 LIMIT 8193
)
SELECT json_build_object(
 'default_transaction_read_only',current_setting('default_transaction_read_only'),
 'transaction_read_only',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),
 'database',current_database(),'role',current_user,'captured_at',current_timestamp,
 'marker',(SELECT row_to_json(m)FROM(SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton)m),
 'character_count',(SELECT count(*)FROM devgame_world.characters WHERE server_id=@SERVER@::uuid),
 'characters',(SELECT json_agg(r)FROM(SELECT character_id::text,version,format_version,encode(sha256(state),'hex') state_sha256 FROM devgame_world.characters WHERE server_id=@SERVER@::uuid ORDER BY character_id LIMIT 51)r),
 'document_count',(SELECT count(*)FROM devgame_world.entities WHERE server_id=@SERVER@::uuid AND kind IN('s3-economy','s3-auction','s3-society','s3-storage','s3-progress','s3-administration','s3-spawn')),
 'documents',(SELECT json_agg(r)FROM(SELECT entity_id::text,kind,version,format_version,tombstone,octet_length(payload) payload_bytes,encode(sha256(payload),'hex') payload_sha256 FROM devgame_world.entities WHERE server_id=@SERVER@::uuid AND kind IN('s3-economy','s3-auction','s3-society','s3-storage','s3-progress','s3-administration','s3-spawn') ORDER BY kind LIMIT 8)r),
 'primary_rows',(SELECT json_agg(r)FROM(SELECT p.id::text operation_id,o.character_id::text actor_id,o.version,octet_length(o.fingerprint) fingerprint_bytes,octet_length(o.result) result_bytes,octet_length(o.world_receipt) receipt_bytes,o.committed_at,(o.committed_at>@BEFORE_AT@::timestamptz AND o.committed_at<=@AFTER_AT@::timestamptz) AS is_new FROM probe p LEFT JOIN devgame_world.operations o ON o.server_id=@SERVER@::uuid AND o.operation_id=p.id ORDER BY p.id)r),
 'history_count',(SELECT count(*)FROM h),
 'history',(SELECT json_agg(r)FROM(SELECT h.entity_id::text,h.kind,h.version,h.format_version,h.tombstone,octet_length(h.payload) payload_bytes,
      h.j->>'format' envelope_format,h.j->>'server' envelope_server,h.j->>'operation' work_operation,h.j->>'unix' envelope_unix,h.j->>'kind' envelope_kind,
      (SELECT json_agg(key ORDER BY key)FROM jsonb_object_keys(h.j)key) envelope_keys,
      (jsonb_typeof(h.j->'format')='number' AND jsonb_typeof(h.j->'server')='string' AND jsonb_typeof(h.j->'operation')='string' AND jsonb_typeof(h.j->'unix')='number' AND jsonb_typeof(h.j->'kind')='string' AND jsonb_typeof(h.j->'rows')='array') envelope_types,
      jsonb_array_length(h.j->'rows') rows_count,
      (SELECT count(*)=count(DISTINCT value#>>'{}')FROM jsonb_array_elements(h.j->'rows')) rows_unique,
      (SELECT bool_and(jsonb_typeof(value)='string' AND (value#>>'{}')~'^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$' AND (value#>>'{}')<>'00000000-0000-0000-0000-000000000000')FROM jsonb_array_elements(h.j->'rows')) all_rows_uuid,
      (SELECT json_agg(n.id::text ORDER BY n.id)FROM old_need n WHERE (h.j->'rows')?n.id::text) matched_old_ids,
      o.character_id::text archive_actor,o.version archive_version,octet_length(o.fingerprint) archive_fingerprint_bytes,octet_length(o.world_receipt) archive_receipt_bytes
    FROM h LEFT JOIN devgame_world.operations o ON o.server_id=h.server_id AND o.operation_id=(h.j->>'operation')::uuid ORDER BY h.entity_id)r),
 'trade_count',(SELECT count(*)FROM t),
 'trades',(SELECT json_agg(r)FROM(SELECT entity_id::text,kind,version,format_version,tombstone,
      j->>'ServerId' envelope_server,j->>'OperationId' operation_id,j->>'EventId' event_id,j->>'ActorId' actor_id,
      j->'Event'->>'Id' nested_event_id,j->'Event'->>'Actor' nested_actor_id,j->'Event'->>'Kind' event_kind,
      j->'Event'->>'Skill' skill,j->'Event'->>'Successful' successful,j->'Event'->>'AwardSimpleActionXp' award_simple,
      j->'Event'->>'TradeTurnover' turnover,primary_actor::text,primary_version,fingerprint_bytes,receipt_bytes,committed_at,is_new
    FROM t ORDER BY entity_id)r)
);
ROLLBACK;
