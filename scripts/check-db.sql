SET NOCOUNT ON;

PRINT '1) Wallet balances (customer wallets). Expect no negative balance:';
SELECT balance, COUNT(*) AS wallets
FROM (
    SELECT wallet_id,
           SUM(CASE direction WHEN 'C' THEN amount ELSE -amount END) AS balance
    FROM ledger_entries
    WHERE account_category = 'CustomerWalletLiability'
    GROUP BY wallet_id
) t
GROUP BY balance
ORDER BY balance;

PRINT '2) Negative balances. Expect 0 rows:';
SELECT wallet_id,
       SUM(CASE direction WHEN 'C' THEN amount ELSE -amount END) AS balance
FROM ledger_entries
WHERE account_category = 'CustomerWalletLiability'
GROUP BY wallet_id
HAVING SUM(CASE direction WHEN 'C' THEN amount ELSE -amount END) < 0;

PRINT '3) Duplicate payments (same customer and idempotency key). Expect 0 rows:';
SELECT customer_user_id, idempotency_key, COUNT(*) AS c
FROM payments
GROUP BY customer_user_id, idempotency_key
HAVING COUNT(*) > 1;

PRINT '4) Payments by status:';
SELECT status, COUNT(*) AS c FROM payments GROUP BY status ORDER BY status;

PRINT '5) Unbalanced journals (debits <> credits). Expect 0 rows:';
SELECT journal_id,
       SUM(CASE direction WHEN 'D' THEN amount ELSE 0 END) AS debits,
       SUM(CASE direction WHEN 'C' THEN amount ELSE 0 END) AS credits
FROM ledger_entries
GROUP BY journal_id
HAVING SUM(CASE direction WHEN 'D' THEN amount ELSE 0 END) <> SUM(CASE direction WHEN 'C' THEN amount ELSE 0 END);
