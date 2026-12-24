# PostgreSQL in 0204

PostgreSQL replaces SQLite in 0204, not 0401, so it's already there when chapter 4 starts. 0202 and 0203 keep their
SQLite file.

## 0204

1. A new Step 1 changes the database, before the outbox and the inbox, which are both about transactions. It also ends
   the need to delete `cardinal.db`.
2. The inbox wraps each handler in a transaction. On PostgreSQL, handlers run at the same time, and can't see what the
   others haven't committed. Two insurers who answer at once could each decide that they're not the last. So the inbox
   step also adds `LockRoundAsync` (`FOR UPDATE`), which moves here from 0401.
3. The double-click handling in `Cover` and `Buy` doesn't change: the exception is outside any transaction of ours. It
   does change in 0401, where `[SendsMessages]` opens one.
4. The tests use a real PostgreSQL in a container, with a database each. `CardinalApp.Receive` goes through the inbox, so
   handlers run in a transaction, as they really do.

## Later Episodes

- 0205 and 0301: the same code changes. 0205's question about `Version` and SQLite needs a new question.
- 0401: loses its database step, and its explanation of `LockRoundAsync`. `LockRequestAsync` is still new there.
- 0401 and 0402: the code doesn't change. Marks, step numbers and line counts do.
- `OVERVIEW.md` and the `nservicebus` skill say where PostgreSQL comes in.

## Checks

Tests in 0204 to 0402. The "every answer at once" test must fail without the lock. Run 0204 and 0205 with Aspire: quotes,
a double click, a purchase, a refund. The site builds, and the marks match the real differences.
