import { useCallback } from 'react';
import { useQueryClient } from '@tanstack/react-query';

export function useInvalidateLedger() {
  const queryClient = useQueryClient();
  return useCallback(async () => {
    await Promise.all(
      ['accounts', 'transactions', 'report', 'balances', 'olapCatalog', 'olapReport'].map((key) =>
        queryClient.invalidateQueries({ queryKey: [key] }),
      ),
    );
  }, [queryClient]);
}
