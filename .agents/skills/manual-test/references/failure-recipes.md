# Failure recipes

Ways to make a server feature fail, wait, or show what it does. The examples use the outbox of the module Families; replace tables and jobs with those of the tested feature.

Run SQL from a file or a here-string, always against `gameover_test`:

```powershell
$sql | docker exec -i gameover-dev-postgres-1 psql -U postgres -d gameover_test -v ON_ERROR_STOP=1
```

Every helper lives in the schema `manual_test`. This removes the helpers and all triggers that use them:

```sql
drop schema manual_test cascade;
```

`dev-test.cs` below stands for `dotnet run ../deploy/compose/scripts/dev-test.cs --`, run from `src/`.

## See short-lived rows, prove one transaction

```sql
create schema if not exists manual_test;
create table manual_test.audit (
    id bigint generated always as identity,
    at timestamptz not null default clock_timestamp(),
    tx xid8 not null default pg_current_xact_id(),
    source text not null,
    operation text not null,
    data jsonb not null
);
create function manual_test.record_change() returns trigger language plpgsql as $$
begin
    insert into manual_test.audit (source, operation, data)
    values (tg_table_name, tg_op, case when tg_op = 'DELETE' then to_jsonb(old) else to_jsonb(new) end);
    return null;
end $$;
create trigger manual_test_audit after insert or update or delete on families.outbox_messages
    for each row execute function manual_test.record_change();
create trigger manual_test_audit after insert or update or delete on families.child_profiles
    for each row execute function manual_test.record_change();
```

After the tested request:

```sql
select id, at, tx, source, operation from manual_test.audit order by id;
```

Equal `tx` values prove that two changes were committed together. A rolled-back change leaves no audit row.

## Refuse a write

```sql
create schema if not exists manual_test;
create function manual_test.refuse() returns trigger language plpgsql as $$
begin
    raise exception 'manual test: % on % refused', tg_op, tg_table_name;
end $$;
create trigger manual_test_refuse before delete on families.outbox_messages
    for each row execute function manual_test.refuse();
```

Allow the write again:

```sql
drop trigger manual_test_refuse on families.outbox_messages;
```

## Make a handler wait

Hold the advisory lock that the handler takes. The key must equal the one the code builds: look it up in the module (`DeviceAccountsLockKey` for this example, with the device ID in lowercase). Run it in a background shell:

```
docker exec gameover-dev-postgres-1 psql -U postgres -d gameover_test -c "select pg_advisory_lock(hashtextextended('device-accounts:<device ID>', 0))" -c "select pg_sleep(20)"
```

The lock ends with the session. To release it earlier, end the session in the database; stopping the `docker exec` client is not enough:

```sql
select pg_terminate_backend(pid) from pg_stat_activity where query like '%pg_sleep%' and pid <> pg_backend_pid();
```

Under 30 seconds the handler waits and succeeds. Above that the default command timeout of Npgsql ends it. That failure is caused by the test, unless real use can hold the lock that long.

The handler of a removed child takes this lock only when the child has a mapped Windows account. Prepare it, taking each ID from the output before:

1. `dev-test.cs parent`, `dev-test.cs fake-device`
2. `dev-test.cs bru Devices/report-accounts.yml`
3. `dev-test.cs bru Families/add-child.yml`
4. `dev-test.cs bru Devices/list-device-accounts.yml`
5. `dev-test.cs bru Devices/map-account.yml --var accountId=<account ID> --var childId=<child ID>`

## Kill the API in the middle of a delivery

1. Prepare a mapped account and hold its lock for 60 seconds, as in "Make a handler wait".
2. In a background shell: `dev-test.cs bru Families/remove-child.yml --var childId=<child ID>`. It waits.
3. Stop the process ID from `dev-test.cs status`: `Stop-Process -Id <ID> -Force`.
4. Check that the event is stored: `select id, occurred_at from families.outbox_messages;` returns one row.
5. Release the lock, then `dev-test.cs up`.
6. Make the row old enough (next recipe) and run `dev-test.cs cleanup`.
7. Check that the row is gone and the effect of the handler is there: `child_id` in `devices.device_accounts` is null.

## Make rows old

Move a timestamp back instead of waiting:

```sql
update families.outbox_messages set occurred_at = now() - interval '6 minutes';
```

Then run `dev-test.cs cleanup`. The job `families-outbox` takes rows that are at least 5 minutes old.

An expired pairing code, with the ID that `fake-device --start-only` printed:

```sql
update devices.pairings set expires_at = now() - interval '1 minute' where id = '<pairing ID>';
```

## Abort a request from the client

1. Copy the collection without `.env`, which holds the client secret: `Copy-Item ../bruno ../.scratch/bruno-copy -Recurse; Remove-Item ../.scratch/bruno-copy/.env -ErrorAction Ignore`.
2. Add `timeout: 2000` under `settings:` of the request in the copy.
3. Make the handler wait, as above.
4. `dev-test.cs bru Families/remove-child.yml --collection ../.scratch/bruno-copy --var childId=<child ID>`. Bruno gives up after two seconds and exits with 1.
5. Check what the server did in the database and in the log, then delete the copy.

## Run two commands at the same time

Run `dev-test.cs status` once first, so that the script is built. Then start both in the background, for example two cleanup jobs, or two parents that confirm the same code:

```powershell
$jobs = 1, 2 | ForEach-Object {
    Start-Job { param($folder, $parent) Set-Location $folder; dotnet run ../deploy/compose/scripts/dev-test.cs -- bru Devices/confirm-pairing.yml --parent $parent --var pairingUserCode=<code> } -ArgumentList $PWD, $_
}
$jobs | Wait-Job | Receive-Job
```

Compare the answers and the rows they leave.

## Migrate existing data

In one clean checkout, with a branch that adds a migration:

1. `git switch --detach origin/main`, then `dev-test.cs up` and create data.
2. `git switch -`, then `dev-test.cs up` again. It keeps the data and applies the new migrations.
3. Check the data and the new columns.

The older commit must contain `dev-test.cs`.
