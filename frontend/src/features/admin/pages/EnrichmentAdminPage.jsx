import { useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import {
  Container, Paper, Typography, Box, Alert, CircularProgress, Chip, Button, Link,
  FormControl, InputLabel, Select, MenuItem,
  Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TablePagination,
} from '@mui/material';
import {
  useEnrichmentAttentionList, useSetEnrichmentSkip, useMarkEnrichmentReviewed,
} from '@/hooks/useEnrichmentAttention';
import { useDemoWriteBlocked } from '@/features/demo/useDemoWriteBlocked';

const OUTCOME_LABELS = {
  NotFound: { label: 'Not found', color: 'warning' },
  FoundIncomplete: { label: 'Incomplete', color: 'info' },
  Failed: { label: 'Failed', color: 'error' },
  Enriched: { label: 'Enriched', color: 'success' },
  Skipped: { label: 'Nothing to do', color: 'default' },
  NeedsReview: { label: 'Needs review', color: 'secondary' },
};

const formatDate = (value) => (value ? new Date(value).toLocaleDateString() : 'Never');

const itemPath = (item) => (item.type === 'Note' ? `/note/${item.id}` : `/media/${item.id}`);

const errMsg = (error, fallback) =>
  error ? (error.response?.data?.error || error.message || fallback) : null;

function EnrichmentAdminPage() {
  const [type, setType] = useState('');
  const [reason, setReason] = useState('');
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(50);

  const listQuery = useEnrichmentAttentionList({ type, reason, page: page + 1, pageSize });
  const skipMutation = useSetEnrichmentSkip();
  const reviewedMutation = useMarkEnrichmentReviewed();
  const demoWriteBlocked = useDemoWriteBlocked();

  const data = listQuery.data;
  const items = data?.items ?? [];
  const loadError = errMsg(listQuery.error, 'Failed to load the list');
  const skipError = errMsg(skipMutation.error, 'Failed to update the item')
    ?? errMsg(reviewedMutation.error, 'Failed to mark the item as reviewed');

  // A filter change starts again from the first page.
  const changeType = (value) => { setType(value); setPage(0); };
  const changeReason = (value) => { setReason(value); setPage(0); };

  return (
    <Container maxWidth="lg" sx={{ py: 4 }}>
      <Typography variant="h4" component="h1" sx={{ mb: 3 }}>
        Enrichment Admin
      </Typography>

      <Paper sx={{ p: 3 }}>
        <Typography variant="h5" component="h2" sx={{ mb: 1 }}>
          Needs attention
        </Typography>
        <Typography variant="body2" sx={{ mb: 2 }}>
          Items whose latest lookup found nothing, found too little or failed, items waiting for
          review, and items set to be skipped. Each row shows the latest attempt only.
        </Typography>

        <Box sx={{ display: 'flex', gap: 2, flexWrap: 'wrap', mb: 2 }}>
          <FormControl size="small" sx={{ minWidth: 180 }}>
            <InputLabel id="attention-type-label">Type</InputLabel>
            <Select
              labelId="attention-type-label"
              label="Type"
              value={type}
              onChange={(e) => changeType(e.target.value)}
            >
              <MenuItem value="">All types</MenuItem>
              {(data?.types ?? []).map((t) => (
                <MenuItem key={t.value} value={t.value}>{t.value} ({t.count})</MenuItem>
              ))}
            </Select>
          </FormControl>

          <FormControl size="small" sx={{ minWidth: 280, maxWidth: '100%' }}>
            <InputLabel id="attention-reason-label">Reason</InputLabel>
            <Select
              labelId="attention-reason-label"
              label="Reason"
              value={reason}
              onChange={(e) => changeReason(e.target.value)}
            >
              <MenuItem value="">All reasons</MenuItem>
              {(data?.reasons ?? []).map((r) => (
                <MenuItem key={r.value} value={r.value}>{r.value} ({r.count})</MenuItem>
              ))}
            </Select>
          </FormControl>
        </Box>

        {loadError && <Alert severity="error" sx={{ mb: 2 }}>{loadError}</Alert>}
        {skipError && <Alert severity="error" sx={{ mb: 2 }}>{skipError}</Alert>}

        {listQuery.isLoading ? (
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 4 }}>
            <CircularProgress aria-label="Loading the list" />
          </Box>
        ) : !loadError && items.length === 0 ? (
          <Alert severity="success">
            {type || reason ? 'No items match these filters.' : 'Nothing needs attention.'}
          </Alert>
        ) : (
          <>
            <TableContainer>
              <Table size="small" aria-label="Items that need attention">
                <TableHead>
                  <TableRow>
                    <TableCell>Title</TableCell>
                    <TableCell>Type</TableCell>
                    <TableCell>Outcome</TableCell>
                    <TableCell>Reason</TableCell>
                    <TableCell>Last attempt</TableCell>
                    <TableCell align="right">Not found</TableCell>
                    <TableCell>Actions</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {items.map((item) => {
                    const outcome = OUTCOME_LABELS[item.outcome];
                    const saving = skipMutation.isPending && skipMutation.variables?.id === item.id;
                    const markingReviewed = reviewedMutation.isPending && reviewedMutation.variables?.id === item.id;
                    return (
                      <TableRow key={item.id} hover>
                        <TableCell>
                          <Link component={RouterLink} to={itemPath(item)}>{item.title}</Link>
                        </TableCell>
                        <TableCell>{item.type}</TableCell>
                        <TableCell>
                          <Box sx={{ display: 'flex', gap: 0.5, flexWrap: 'wrap' }}>
                            {outcome && <Chip size="small" label={outcome.label} color={outcome.color} />}
                            {item.skipEnrichment && <Chip size="small" label="Skipped" variant="outlined" />}
                          </Box>
                        </TableCell>
                        <TableCell>{item.reason ?? ''}</TableCell>
                        <TableCell>{formatDate(item.lastAttemptAt)}</TableCell>
                        <TableCell align="right">{item.notFoundCount}</TableCell>
                        <TableCell>
                          <Box sx={{ display: 'flex', gap: 1, flexWrap: 'wrap' }}>
                            {item.outcome === 'NeedsReview' && (
                              <Button
                                size="small"
                                variant="contained"
                                disabled={markingReviewed || demoWriteBlocked}
                                onClick={() => reviewedMutation.mutate({ id: item.id })}
                                aria-label={`Mark ${item.title} as reviewed`}
                              >
                                Mark as reviewed
                              </Button>
                            )}
                            <Button
                              size="small"
                              variant="outlined"
                              disabled={saving || demoWriteBlocked}
                              onClick={() => skipMutation.mutate({ id: item.id, skip: !item.skipEnrichment })}
                              aria-label={`${item.skipEnrichment ? 'Stop skipping' : 'Skip'} ${item.title}`}
                            >
                              {item.skipEnrichment ? 'Stop skipping' : 'Skip'}
                            </Button>
                            {item.type !== 'Note' && (
                              <Button
                                size="small"
                                component={RouterLink}
                                to={`/media/${item.id}/edit`}
                                aria-label={`Edit ${item.title}`}
                              >
                                Edit
                              </Button>
                            )}
                          </Box>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </TableContainer>
            <TablePagination
              component="div"
              count={data?.totalCount ?? 0}
              page={page}
              onPageChange={(_event, next) => setPage(next)}
              rowsPerPage={pageSize}
              onRowsPerPageChange={(e) => { setPageSize(parseInt(e.target.value, 10)); setPage(0); }}
              rowsPerPageOptions={[25, 50, 100, 200]}
            />
          </>
        )}
      </Paper>
    </Container>
  );
}

export default EnrichmentAdminPage;
