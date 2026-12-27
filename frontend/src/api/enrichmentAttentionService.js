import { apiClient } from './apiClient';

// Items whose latest enrichment attempt found nothing, found too little or failed,
// plus items set to be skipped. Blank filters are left off the request.
export const getEnrichmentAttentionList = async ({ type, reason, page = 1, pageSize = 50 } = {}) => {
  const params = { page, pageSize };
  if (type) params.type = type;
  if (reason) params.reason = reason;
  const response = await apiClient.get('/admin/enrichment/attention', { params });
  return response.data;
};

export const setEnrichmentSkip = async (id, skip) => {
  const response = await apiClient.put(`/admin/enrichment/attention/${id}/skip`, { skip });
  return response.data;
};
