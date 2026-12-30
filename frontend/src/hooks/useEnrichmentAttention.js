import { useQuery, useMutation, useQueryClient, keepPreviousData } from '@tanstack/react-query';
import { getEnrichmentAttentionList, setEnrichmentSkip, markEnrichmentReviewed } from '../api/enrichmentAttentionService';
import { enrichmentAttentionKeys } from '../api/queryKeys';

export function useEnrichmentAttentionList(filters, options = {}) {
  return useQuery({
    queryKey: enrichmentAttentionKeys.list(filters),
    queryFn: () => getEnrichmentAttentionList(filters),
    // Keep the current rows on screen while the next page or filter loads.
    placeholderData: keepPreviousData,
    ...options,
  });
}

export function useSetEnrichmentSkip() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, skip }) => setEnrichmentSkip(id, skip),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: enrichmentAttentionKeys.all }),
  });
}

export function useMarkEnrichmentReviewed() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id }) => markEnrichmentReviewed(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: enrichmentAttentionKeys.all }),
  });
}
