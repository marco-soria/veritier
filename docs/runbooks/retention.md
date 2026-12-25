# Retention

An admin erases the customer data of files whose period is over (ADR-0022). **Nothing brings the data back** except a backup, and backups are
kept for about 8 days. The periods are demo values, not legal advice.

## Erase what is due
1. Sign in with the admin account, open "Audit" and run the check. Go on only with "Everything matches.".
2. Open "Retention". It shows the periods, how many files are due and the first ones.
3. Select "Erase the … files that are due" and confirm. You can leave the page: what was erased is saved, and a new run does the rest.
   "The run stopped" with "Continue" means that VeriTier could not be reached. What was erased stays erased. Wait until the message at the top is gone and
   select "Continue": it goes on where it stopped, and nothing is erased twice. "At least" in the sum means that one answer was lost.
4. Read the message at the end. It says how many files were erased and names the first 10 that were refused.
5. Run the check in "Audit" again and keep the new head ([audit-check.md](audit-check.md)).

Nobody is told that files are due, so look at the page from time to time.

## A customer asks for it

| The file | What to do |
| --- | --- |
| Draft | As an admin, open the file and select "Erase at the customer’s request" |
| Approved, in review or sent back | An analyst or a reviewer ends the relationship. It is due 7 days later |
| Submitted | It needs a decision first |
| Rejected or closed | It waits for its period, which its page shows |

Then add it to the list of ids below.

## Keep the ids for a restore
**The owner keeps this list outside the VPS and its backups, in the password manager, beside the kept heads of the audit trail.** One line for each
file that was closed, or erased as a draft on request: the date, the id and which of the two. The id is the last part of the address of the
file, and "Audit" links each entry. No name and no reason.

A line can go when it is older than the oldest backup, which is after about 9 days.

## After a restore
The data of every file that was erased after the backup is back. Before anybody works on the restored database:

1. Run the check with a kept head from before the backup, as in [audit-check.md](audit-check.md).
2. Go through the list of ids, all lines that are newer than the backup:

   | The line says | The file is now | What to do |
   | --- | --- | --- |
   | Erased on request | A draft again | An admin erases it again on its page |
   | Closed | Open again, also when its data had been erased | An analyst or a reviewer ends the relationship again |

   For a closing whose reason nobody remembers, select "We ended it". Its period starts again, so its data stays for 7 days from now.
3. Open "Retention" and erase what is due. The page finds these by itself: files that were closed or rejected before the backup, and old drafts.
4. A file that was rejected after the backup waits for its decision again. Its period starts with the new one.
5. Run the check again and keep the new head.

If the old database can still be read, compare the list with it before it is replaced. This only reads:

```bash
PG=$(sudo docker ps -q --filter label=com.docker.compose.service=postgres --filter network=finguard-db-net)
sudo docker exec -e PGOPTIONS='-c default_transaction_read_only=on' "$PG" psql -X -At -v ON_ERROR_STOP=1 -U postgres -d veritier -c "SELECT time, entity_id, action FROM audit_entries WHERE action IN ('CustomerFileClosed', 'CustomerFileErased') ORDER BY sequence"
```

An erasure of a file without a closing in that answer is one of a draft or of a rejected file.

## A file was refused
"… not erased, because it does not agree with the audit trail" means that a row of the file was changed behind the back of the application. An
erasure would remove the proof, so the file stays whole and due, and the others go on.

1. **Change nothing.** Do not erase it by hand.
2. Run the check in "Audit" and follow "When there is a problem" in [audit-check.md](audit-check.md).
3. When the cause is known and the row is as it was, start a new run. There is no way to erase it against the check.

## The cleanup is pending
"The database has not finished cleaning up": the data is gone from every page and every query of the application, and traces can be left in the
database.

1. Select "Clean up now" on "Retention". It is there when no file is due; otherwise the next run does it.
2. If it stays, look in the log of the api for "The cleanup after an erasure did not finish". It has the code of PostgreSQL and no value.
   "Refused" means that the role of the api does not own a table.

The page does not show two cases (ADR-0022): dead rows that an audit check or a backup still saw, and a crash while another cleanup was finishing. The
next erasure repairs both.
