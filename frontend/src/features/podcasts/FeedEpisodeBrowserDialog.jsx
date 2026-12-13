import React, { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
    Box, Typography, Button, IconButton, CircularProgress, Alert, Tooltip, Checkbox,
    Dialog, DialogTitle, DialogContent, DialogActions, TextField, InputAdornment,
    ToggleButton, ToggleButtonGroup, FormControlLabel, Switch,
    List, ListItem, ListItemIcon, ListItemText, Paper, useMediaQuery, useTheme,
} from '@mui/material';
import { CheckCircle, Refresh, Search, Close as CloseIcon } from '@mui/icons-material';
import {
    usePodcastFeedEpisodes,
    useRefreshPodcastFeedEpisodes,
    useImportPodcastEpisodesFromFeed,
} from '@/hooks/usePodcast';
import DemoWriteGuard from '@/features/demo/DemoWriteGuard';
import { DEMO_IMPORT_BLOCKED } from '@/features/demo/demoMessages';

const PAGE_SIZE = 50;
// Matches the server's cap on POST /podcast/episodes/from-feed/bulk.
export const MAX_SELECTED = 50;
const SEARCH_DELAY_MS = 350;

const formatDuration = (seconds) => {
    if (!seconds) return null;
    const h = Math.floor(seconds / 3600);
    const m = Math.floor((seconds % 3600) / 60);
    const s = seconds % 60;
    return h > 0 ? `${h}:${m.toString().padStart(2, '0')}:${s.toString().padStart(2, '0')}` : `${m}:${s.toString().padStart(2, '0')}`;
};

// The API's rate limiter answers 429 with no message of its own.
const errorText = (err, fallback) =>
    err?.response?.data?.error
    || (err?.response?.status === 429 ? 'Too many requests in the last minute. Wait a moment and try again.' : fallback);

// A feed item is identified by its guid, or by its audio URL when it has none.
const itemKey = (item) => item.guid || item.audioUrl || item.title;
const itemRef = (item) => (item.guid ? { guid: item.guid } : { audioUrl: item.audioUrl });

// "S2 · E5 · 3/14/2026 · 45:10", leaving out whatever the feed does not give.
const itemDetails = (item) => [
    item.seasonNumber != null ? `S${item.seasonNumber}` : null,
    item.episodeNumber != null ? `E${item.episodeNumber}` : null,
    item.publishedAt ? new Date(item.publishedAt).toLocaleDateString() : null,
    formatDuration(item.durationSeconds),
].filter(Boolean).join(' · ');

const summaryMessage = ({ createdCount, existingCount, failedCount }) => [
    createdCount ? `Imported ${createdCount} episode${createdCount === 1 ? '' : 's'}` : null,
    existingCount ? `${existingCount} already in your library` : null,
    failedCount ? `${failedCount} failed` : null,
].filter(Boolean).join(' · ');

/**
 * Browses every episode in the series' feed and imports the ones you pick.
 * Search, sort and "hide imported" run on the server across the whole feed;
 * the server marks each row with existingEpisodeId when it is already stored.
 */
function FeedEpisodeBrowserDialog({ open, onClose, seriesId, onSnackbar }) {
    const navigate = useNavigate();
    const theme = useTheme();
    const fullScreen = useMediaQuery(theme.breakpoints.down('sm'));

    const [searchInput, setSearchInput] = useState('');
    const [search, setSearch] = useState('');
    const [sort, setSort] = useState('newest');
    const [hideImported, setHideImported] = useState(false);
    // key -> { guid } | { audioUrl }; kept across searches so picks from several searches add up.
    const [selected, setSelected] = useState(() => new Map());

    useEffect(() => {
        const timer = setTimeout(() => setSearch(searchInput.trim()), SEARCH_DELAY_MS);
        return () => clearTimeout(timer);
    }, [searchInput]);

    const feedQuery = usePodcastFeedEpisodes(
        seriesId,
        { limit: PAGE_SIZE, q: search, sort, hideImported },
        { enabled: open && !!seriesId, placeholderData: (previous) => previous },
    );
    const refreshFeed = useRefreshPodcastFeedEpisodes();
    const importEpisodes = useImportPodcastEpisodesFromFeed();

    const pages = feedQuery.data?.pages ?? [];
    const items = pages.flatMap((page) => page.items);
    const lastPage = pages.length > 0 ? pages[pages.length - 1] : null;
    const feedItemCount = lastPage?.feedItemCount ?? 0;
    const matchCount = lastPage?.matchCount ?? feedItemCount;
    const filtered = !!search || hideImported;
    const refreshing = refreshFeed.isPending;
    const importing = importEpisodes.isPending;

    const selectable = (item) => item.importable && !item.existingEpisodeId;
    const full = selected.size >= MAX_SELECTED;
    const visibleSelectable = items.filter(selectable);
    const allVisibleSelected = visibleSelectable.length > 0 && visibleSelectable.every((item) => selected.has(itemKey(item)));

    const handleClose = () => {
        setSelected(new Map());
        onClose?.();
    };

    const toggle = (item) => {
        setSelected((prev) => {
            const next = new Map(prev);
            const key = itemKey(item);
            if (next.has(key)) next.delete(key);
            else if (next.size < MAX_SELECTED) next.set(key, itemRef(item));
            return next;
        });
    };

    const toggleAllVisible = () => {
        setSelected((prev) => {
            const next = new Map(prev);
            if (allVisibleSelected) {
                visibleSelectable.forEach((item) => next.delete(itemKey(item)));
            } else {
                for (const item of visibleSelectable) {
                    if (next.size >= MAX_SELECTED) break;
                    next.set(itemKey(item), itemRef(item));
                }
            }
            return next;
        });
    };

    const handleImport = () => {
        importEpisodes.mutate(
            { seriesId, items: [...selected.values()] },
            {
                onSuccess: (result) => {
                    setSelected(new Map());
                    const firstError = result.items?.find((i) => i.status === 'failed')?.error;
                    onSnackbar?.({
                        open: true,
                        message: summaryMessage(result) + (firstError ? ` (${firstError})` : ''),
                        severity: result.failedCount ? 'warning' : result.createdCount ? 'success' : 'info',
                    });
                },
                onError: (err) => onSnackbar?.({
                    open: true,
                    message: errorText(err, 'Failed to import the episodes'),
                    severity: 'error',
                }),
            },
        );
    };

    const handleRefresh = () => {
        refreshFeed.mutate(seriesId, {
            onError: (err) => onSnackbar?.({
                open: true,
                message: errorText(err, 'Failed to refresh the feed'),
                severity: 'error',
            }),
        });
    };

    const renderStatus = (item) => {
        if (item.existingEpisodeId) {
            return (
                <Tooltip title="In your library — open it">
                    <IconButton
                        edge="start"
                        onClick={() => navigate(`/podcast-episode/${item.existingEpisodeId}`)}
                        aria-label={`View ${item.title}`}
                    >
                        <CheckCircle color="success" />
                    </IconButton>
                </Tooltip>
            );
        }
        if (!item.importable) {
            return (
                <Tooltip title="This feed item has no guid or audio link, so it can't be imported">
                    <Box component="span" sx={{ width: 42, textAlign: 'center' }}>—</Box>
                </Tooltip>
            );
        }
        const checked = selected.has(itemKey(item));
        return (
            <Checkbox
                edge="start"
                checked={checked}
                disabled={importing || (!checked && full)}
                onChange={() => toggle(item)}
                inputProps={{ 'aria-label': `Select ${item.title}` }}
            />
        );
    };

    const countText = filtered
        ? `Showing ${items.length} of ${matchCount} matching episodes (${feedItemCount} in the feed)`
        : `Showing ${items.length} of ${feedItemCount} episodes in the feed`;

    return (
        <Dialog open={open} onClose={handleClose} maxWidth="md" fullWidth fullScreen={fullScreen}>
            <DialogTitle sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                All Episodes
                <Box>
                    <Tooltip title="Re-read the feed">
                        <span>
                            <IconButton onClick={handleRefresh} size="small" disabled={refreshing || feedQuery.isLoading} aria-label="Refresh feed">
                                <Refresh />
                            </IconButton>
                        </span>
                    </Tooltip>
                    <IconButton onClick={handleClose} size="small" aria-label="Close"><CloseIcon /></IconButton>
                </Box>
            </DialogTitle>
            <DialogContent dividers sx={{ px: { xs: 1.5, sm: 3 } }}>
                <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.5, alignItems: 'center', mb: 2 }}>
                    <TextField
                        size="small"
                        placeholder="Search episodes"
                        helperText='Words, "212" or "S2E5"'
                        value={searchInput}
                        onChange={(e) => setSearchInput(e.target.value)}
                        sx={{ flex: '1 1 220px' }}
                        inputProps={{ 'aria-label': 'Search episodes' }}
                        InputProps={{
                            startAdornment: <InputAdornment position="start"><Search fontSize="small" /></InputAdornment>,
                            endAdornment: searchInput ? (
                                <InputAdornment position="end">
                                    <IconButton size="small" onClick={() => setSearchInput('')} aria-label="Clear search">
                                        <CloseIcon fontSize="small" />
                                    </IconButton>
                                </InputAdornment>
                            ) : null,
                        }}
                    />
                    <ToggleButtonGroup
                        size="small"
                        exclusive
                        value={sort}
                        onChange={(_e, value) => value && setSort(value)}
                        aria-label="Sort order"
                    >
                        <ToggleButton value="newest">Newest</ToggleButton>
                        <ToggleButton value="oldest">Oldest</ToggleButton>
                    </ToggleButtonGroup>
                    <FormControlLabel
                        control={<Switch size="small" checked={hideImported} onChange={(e) => setHideImported(e.target.checked)} />}
                        label="Hide imported"
                    />
                </Box>

                {feedQuery.isLoading || refreshing ? (
                    <Box textAlign="center" py={4}><CircularProgress /><Typography sx={{ mt: 2 }}>Reading the feed...</Typography></Box>
                ) : feedQuery.isError && items.length === 0 ? (
                    <Alert severity="error">
                        {errorText(feedQuery.error, "Couldn't read this show's feed. Try again later.")}
                    </Alert>
                ) : items.length === 0 ? (
                    <Alert severity="info">
                        {filtered ? 'No episodes match.' : "This show's feed has no episodes."}
                    </Alert>
                ) : (
                    <>
                        {visibleSelectable.length > 0 && (
                            <FormControlLabel
                                sx={{ ml: 0.5, mb: 0.5 }}
                                control={(
                                    <Checkbox
                                        size="small"
                                        checked={allVisibleSelected}
                                        indeterminate={!allVisibleSelected && visibleSelectable.some((item) => selected.has(itemKey(item)))}
                                        disabled={importing}
                                        onChange={toggleAllVisible}
                                    />
                                )}
                                label="Select all shown"
                            />
                        )}
                        <Paper sx={{ maxHeight: fullScreen ? 'none' : 440, overflowY: 'auto' }}>
                            <List dense disablePadding>
                                {items.map((item) => (
                                    <ListItem key={itemKey(item)} divider sx={{ alignItems: 'flex-start' }}>
                                        <ListItemIcon sx={{ minWidth: 48, mt: 0.25 }}>{renderStatus(item)}</ListItemIcon>
                                        <ListItemText
                                            primary={item.title || 'Untitled episode'}
                                            secondary={itemDetails(item) || null}
                                            primaryTypographyProps={{ fontWeight: 500 }}
                                        />
                                    </ListItem>
                                ))}
                            </List>
                        </Paper>
                        {feedQuery.isError && (
                            // A failed reload or "Load More" keeps the episodes already shown.
                            <Alert severity="warning" sx={{ mt: 2 }}>
                                {errorText(feedQuery.error, "Couldn't load more episodes. Try again in a moment.")}
                            </Alert>
                        )}
                        <Box sx={{ mt: 2, display: 'flex', flexWrap: 'wrap', gap: 1, justifyContent: 'space-between', alignItems: 'center' }}>
                            <Typography variant="caption" color="text.secondary">{countText}</Typography>
                            {feedQuery.hasNextPage && (
                                <Button
                                    size="small"
                                    variant="contained"
                                    onClick={() => feedQuery.fetchNextPage()}
                                    disabled={feedQuery.isFetchingNextPage}
                                >
                                    {feedQuery.isFetchingNextPage ? 'Loading...' : 'Load More'}
                                </Button>
                            )}
                        </Box>
                    </>
                )}
            </DialogContent>
            <DialogActions sx={{ justifyContent: 'space-between', px: 3 }}>
                <Typography variant="body2" color="text.secondary">
                    {selected.size > 0 ? `${selected.size} selected${full ? ` (max ${MAX_SELECTED})` : ''}` : ''}
                </Typography>
                <Box>
                    <Button onClick={handleClose} sx={{ color: '#fcfafa', mr: 1 }}>Close</Button>
                    <DemoWriteGuard title={DEMO_IMPORT_BLOCKED}>
                        <Button
                            variant="contained"
                            onClick={handleImport}
                            disabled={selected.size === 0 || importing}
                            startIcon={importing ? <CircularProgress size={16} color="inherit" /> : null}
                        >
                            {importing ? 'Importing...' : `Import selected${selected.size ? ` (${selected.size})` : ''}`}
                        </Button>
                    </DemoWriteGuard>
                </Box>
            </DialogActions>
        </Dialog>
    );
}

export default FeedEpisodeBrowserDialog;
