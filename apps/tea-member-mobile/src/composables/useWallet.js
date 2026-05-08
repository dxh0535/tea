export function calculateWalletUsedAmount({ enabled, amount, balance }) {
  const normalizedAmount = Math.max(0, Number(amount || 0));
  const normalizedBalance = Math.max(0, Number(balance || 0));
  if (!enabled || normalizedAmount <= 0) return 0;
  return Math.min(normalizedBalance, normalizedAmount);
}

export function calculateExternalPayAmount({ amount, walletUsedAmount }) {
  return Math.max(0, Number(amount || 0) - Number(walletUsedAmount || 0));
}
