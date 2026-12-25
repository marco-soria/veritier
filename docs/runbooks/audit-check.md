# Check the audit trail

An Admin compares the audit trail with the rest of the database (ADR-0018). The check changes nothing and writes no entry. It took
less than 2 s with 20,000 files.

## When
- After a restore, before anybody works on the restored database.
- Before and after an erasure ([retention.md](retention.md)).
- After a rollback, and again after the return to the newer release.
- When there is a doubt, and from time to time to keep a new head.

## Run it
1. Sign in with the admin account and open "Audit".
2. With a kept head, paste it into "Kept head" and select "Check with the kept head". Without one, select "Run the check".
3. The result must be "Everything matches.", and with a kept head also "The kept head still matches."

"Another check is running": wait a moment and try again. When VeriTier cannot be reached, the check is not repeated by itself: run it again.

## Keep the head
Select "Copy the head" and save it with its date **outside the VPS and its backups**, for example in the password manager. Whoever can
change the database must not be able to change it. Keep the older heads: each one proves the trail up to its own entry.

The page offers a head only when everything matches.

After a restore, a head that is newer than the backup is reported as missing, because those entries were never in it. Check
with the newest head from before the backup. That one must match. Data that was erased after the backup is back: go on with
[retention.md](retention.md).

## When there is a problem
1. **Change nothing.** Do not correct a row or an entry: that removes the proof and can cause more failures.
2. Take a backup: run the `veritier` backup job by hand in Dokploy and wait until it ends. Keep the older backups.
3. Save the result: the groups, the codes, the ids and the entries.
4. Look for the cause:

   | What it says | Look at |
   | --- | --- |
   | A stored value cannot be read | Was there a rollback? An older release does not know what a newer one wrote. Return to the newer one and check again |
   | Only the kept head | Was there a restore from before that head? Was it copied whole, and from this database? |
   | One file or one case in several groups | One change gives several failures. Start with the first group |
   | Something else | Who had access to the database, and when. Compare with a restored copy of an older backup, never in production |

5. If a restore is the answer, follow the restore runbook in `marcosoria-infra`, then run this check again.

## What it does not prove
It does not see a change of the personal or declared data of a file, of its creation time or its version, or of the entries of a published
list. Whoever controls the database can write the whole trail again; only a head that they cannot change shows that. Of an erased file it
proves that nothing is left and that the counts fit, and not what the data was.
