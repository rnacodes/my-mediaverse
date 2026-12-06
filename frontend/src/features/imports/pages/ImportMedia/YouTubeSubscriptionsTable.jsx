import React, { useMemo, useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import {
    Box, Typography, Button, Alert, CircularProgress, Checkbox, TextField,
    Table, TableBody, TableCell, TableContainer, TableHead, TableRow
} from '@mui/material';
import { useMyYouTubeSubscriptions, useImportSubscribedYouTubeChannel } from '@/hooks/useYoutube';
import WhiteOutlineButton from '@/shared/WhiteOutlineButton';
import DemoWriteGuard from '@/features/demo/DemoWriteGuard';
import { DEMO_IMPORT_BLOCKED } from '@/features/demo/demoMessages';

// YouTube serves at most this many subscriptions through its API.
export const SUBSCRIPTION_LIMIT = 1000;

const errorText = (err, fallback) => err?.response?.data?.error || err?.message || fallback;

// The connected account's subscriptions, to pick channels for the library. "Import selected"
// imports each channel on its own (the channel only, no uploads); each import also links any
// stored videos from that channel. A used-up quota stops the run.
function YouTubeSubscriptionsTable({ enabled, onSnackbar }) {
    const subscriptionsQuery = useMyYouTubeSubscriptions({ enabled });
    const importChannel = useImportSubscribedYouTubeChannel();
    const [filter, setFilter] = useState('');
    const [selected, setSelected] = useState(() => new Set());
    const [progress, setProgress] = useState(null);

    const subscriptions = useMemo(() => subscriptionsQuery.data ?? [], [subscriptionsQuery.data]);
    const visible = useMemo(() => {
        const needle = filter.trim().toLowerCase();
        return needle
            ? subscriptions.filter((s) => (s.title ?? '').toLowerCase().includes(needle))
            : subscriptions;
    }, [subscriptions, filter]);
    const selectable = visible.filter((s) => !s.importedId);
    const allVisibleSelected = selectable.length > 0 && selectable.every((s) => selected.has(s.channelId));
    const running = progress !== null;

    const toggle = (channelId) => setSelected((current) => {
        const next = new Set(current);
        if (next.has(channelId)) next.delete(channelId); else next.add(channelId);
        return next;
    });

    const toggleAllVisible = () => setSelected((current) => {
        const next = new Set(current);
        selectable.forEach((s) => (allVisibleSelected ? next.delete(s.channelId) : next.add(s.channelId)));
        return next;
    });

    const handleImportSelected = async () => {
        const queue = subscriptions.filter((s) => selected.has(s.channelId) && !s.importedId);
        let imported = 0;
        const failed = [];
        let quotaStop = false;

        for (let i = 0; i < queue.length; i += 1) {
            const channel = queue[i];
            setProgress({ done: i, total: queue.length });
            try {
                await importChannel.mutateAsync(channel.channelId);
                imported += 1;
                setSelected((current) => {
                    const next = new Set(current);
                    next.delete(channel.channelId);
                    return next;
                });
            } catch (err) {
                if (err?.response?.data?.quotaExceeded) {
                    quotaStop = true;
                    break;
                }
                failed.push(channel.title ?? channel.channelId);
            }
        }
        setProgress(null);

        const parts = [`${imported} channel${imported === 1 ? '' : 's'} imported`];
        if (failed.length) parts.push(`${failed.length} failed (${failed.join(', ')})`);
        if (quotaStop) parts.push("stopped: YouTube's daily quota is used up, so try the rest after it resets");
        onSnackbar?.({
            open: true,
            message: `${parts.join('; ')}.`,
            severity: failed.length || quotaStop ? 'warning' : 'success',
        });
    };

    return (
        <Box sx={{ mt: 3 }}>
            <Typography variant="h6" sx={{ mb: 1 }}>Your subscriptions</Typography>
            <Typography variant="body2" sx={{ mb: 1.5, opacity: 0.8 }}>
                Pick channels to add to your library. Only the channel is added, not its videos;
                videos you already have from that channel are linked to it.
            </Typography>

            {subscriptionsQuery.isLoading && <CircularProgress size={24} />}
            {subscriptionsQuery.isError && (
                <Alert severity="error">
                    {errorText(subscriptionsQuery.error, 'Could not list your subscriptions.')}
                </Alert>
            )}
            {subscriptionsQuery.data && subscriptions.length === 0 && (
                <Typography variant="body2">This account has no subscriptions.</Typography>
            )}
            {subscriptions.length > 0 && (
                <>
                    {subscriptions.length >= SUBSCRIPTION_LIMIT && (
                        <Alert severity="info" sx={{ mb: 1.5 }}>
                            YouTube lists at most {SUBSCRIPTION_LIMIT.toLocaleString()} subscriptions, so some may be missing.
                        </Alert>
                    )}
                    <Box sx={{ display: 'flex', gap: 2, alignItems: 'center', flexWrap: 'wrap', mb: 1.5 }}>
                        <TextField
                            size="small"
                            label="Filter channels"
                            value={filter}
                            onChange={(e) => setFilter(e.target.value)}
                        />
                        <DemoWriteGuard title={DEMO_IMPORT_BLOCKED}>
                            <WhiteOutlineButton
                                size="small"
                                onClick={handleImportSelected}
                                disabled={running || selected.size === 0}
                            >
                                {running
                                    ? `Importing ${progress.done + 1} of ${progress.total}...`
                                    : `Import selected (${selected.size})`}
                            </WhiteOutlineButton>
                        </DemoWriteGuard>
                        <Typography variant="body2" sx={{ opacity: 0.8 }}>
                            {subscriptions.length} subscriptions, {subscriptions.filter((s) => s.importedId).length} in your library
                        </Typography>
                    </Box>
                    <TableContainer sx={{ maxHeight: 480 }}>
                        <Table size="small" stickyHeader aria-label="My YouTube subscriptions">
                            <TableHead>
                                <TableRow>
                                    <TableCell padding="checkbox">
                                        <Checkbox
                                            checked={allVisibleSelected}
                                            indeterminate={!allVisibleSelected && selectable.some((s) => selected.has(s.channelId))}
                                            onChange={toggleAllVisible}
                                            disabled={running || selectable.length === 0}
                                            inputProps={{ 'aria-label': 'Select all shown channels' }}
                                        />
                                    </TableCell>
                                    <TableCell>Channel</TableCell>
                                    <TableCell align="right" />
                                </TableRow>
                            </TableHead>
                            <TableBody>
                                {visible.map((subscription) => (
                                    <TableRow key={subscription.channelId}>
                                        <TableCell padding="checkbox">
                                            {!subscription.importedId && (
                                                <Checkbox
                                                    checked={selected.has(subscription.channelId)}
                                                    onChange={() => toggle(subscription.channelId)}
                                                    disabled={running}
                                                    inputProps={{ 'aria-label': `Select ${subscription.title}` }}
                                                />
                                            )}
                                        </TableCell>
                                        <TableCell>{subscription.title}</TableCell>
                                        <TableCell align="right">
                                            {subscription.importedId && (
                                                <Button
                                                    size="small"
                                                    component={RouterLink}
                                                    to={`/youtube-channel/${subscription.importedId}`}
                                                    sx={{ color: 'inherit', textTransform: 'none' }}
                                                >
                                                    In library
                                                </Button>
                                            )}
                                        </TableCell>
                                    </TableRow>
                                ))}
                            </TableBody>
                        </Table>
                    </TableContainer>
                </>
            )}
        </Box>
    );
}

export default YouTubeSubscriptionsTable;
