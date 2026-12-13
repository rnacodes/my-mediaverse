import { describe, it, expect, vi } from 'vitest';
import { http, HttpResponse } from 'msw';
import { renderWithProviders, screen, within, waitFor } from '@/test/test-utils';
import { server } from '@/test/mocks/server';
import { API_BASE } from '@/test/mocks/handlers';
import { makeFeedEpisodeItem, makeFeedEpisodesPage } from '@/test/factories/podcast';
import FeedEpisodeBrowserDialog from './FeedEpisodeBrowserDialog';

// FeedEpisodeBrowserDialog pages through GET /podcast/series/:id/feed-episodes
// (offset/limit plus q/sort/hideImported, applied by the server; refresh=true
// makes the server re-read the feed) and imports the checked rows with one
// POST /podcast/episodes/from-feed/bulk. It fetches nothing while closed.
vi.setConfig({ testTimeout: 30000 });

const SERIES_ID = 'podcast-series-1';

const renderDialog = (props = {}) => {
  const onSnackbar = vi.fn();
  const onClose = vi.fn();
  return {
    onSnackbar,
    onClose,
    ...renderWithProviders(
      <FeedEpisodeBrowserDialog open seriesId={SERIES_ID} onClose={onClose} onSnackbar={onSnackbar} {...props} />,
    ),
  };
};

const items = (count, start = 1) =>
  Array.from({ length: count }, (_, i) =>
    makeFeedEpisodeItem({ guid: `guid-${start + i}`, title: `Episode ${start + i}` }),
  );

describe('FeedEpisodeBrowserDialog', () => {
  it('does not read the feed while closed', () => {
    let called = false;
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, () => {
        called = true;
        return HttpResponse.json(makeFeedEpisodesPage());
      }),
    );

    renderDialog({ open: false });

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(called).toBe(false);
  });

  it('lists the first page with episode details, and loads the next page by offset', async () => {
    const offsets = [];
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, ({ request }) => {
        const offset = Number(new URL(request.url).searchParams.get('offset'));
        offsets.push(offset);
        const page = offset === 0
          ? [makeFeedEpisodeItem({ guid: 'guid-1', title: 'Episode 1', seasonNumber: 2, episodeNumber: 5 }), ...items(49, 2)]
          : items(5, 51);
        return HttpResponse.json(makeFeedEpisodesPage({ feedItemCount: 55, matchCount: 55, offset, items: page }));
      }),
    );

    const { user } = renderDialog();

    expect(await screen.findByText('Episode 1')).toBeInTheDocument();
    expect(screen.getByText(/S2 · E5 · .* · 30:00/)).toBeInTheDocument();
    expect(screen.getByText(/showing 50 of 55 episodes in the feed/i)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /load more/i }));

    expect(await screen.findByText('Episode 55')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /load more/i })).not.toBeInTheDocument();
    expect(offsets).toEqual([0, 50]);
  });

  it('sends the search, sort and hide-imported choices to the server', async () => {
    const requests = [];
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, ({ request }) => {
        const params = new URL(request.url).searchParams;
        requests.push({ q: params.get('q'), sort: params.get('sort'), hideImported: params.get('hideImported') });
        return HttpResponse.json(
          makeFeedEpisodesPage({ feedItemCount: 300, matchCount: 1, items: [makeFeedEpisodeItem({ title: 'Episode 212' })] }),
        );
      }),
    );

    const { user } = renderDialog();
    await screen.findByText('Episode 212');

    await user.type(screen.getByRole('textbox', { name: /search episodes/i }), '212');
    await waitFor(() => expect(requests.at(-1)).toEqual({ q: '212', sort: 'newest', hideImported: null }));
    expect(await screen.findByText(/showing 1 of 1 matching episodes \(300 in the feed\)/i)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Oldest' }));
    await user.click(screen.getByRole('checkbox', { name: /hide imported/i }));

    await waitFor(() => expect(requests.at(-1)).toEqual({ q: '212', sort: 'oldest', hideImported: 'true' }));
  });

  it('imports the selected rows in one bulk request, by guid or by audio URL', async () => {
    let captured;
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, () =>
        HttpResponse.json(
          makeFeedEpisodesPage({
            feedItemCount: 3,
            items: [
              makeFeedEpisodeItem({ guid: 'guid-1', title: 'Episode 1' }),
              makeFeedEpisodeItem({ guid: null, title: 'No Guid', audioUrl: 'https://example.com/a.mp3' }),
              makeFeedEpisodeItem({ guid: 'guid-3', title: 'Episode 3' }),
            ],
          }),
        ),
      ),
      http.post(`${API_BASE}/podcast/episodes/from-feed/bulk`, async ({ request }) => {
        captured = await request.json();
        return HttpResponse.json({
          seriesId: SERIES_ID, createdCount: 1, existingCount: 1, failedCount: 0, items: [],
        });
      }),
    );

    const { user, onSnackbar } = renderDialog();

    await screen.findByText('Episode 1');
    expect(screen.getByRole('button', { name: /import selected/i })).toBeDisabled();

    await user.click(screen.getByRole('checkbox', { name: /select episode 1/i }));
    await user.click(screen.getByRole('checkbox', { name: /select no guid/i }));
    await user.click(screen.getByRole('button', { name: /import selected \(2\)/i }));

    await waitFor(() => expect(captured).toEqual({
      seriesId: SERIES_ID,
      items: [{ guid: 'guid-1' }, { audioUrl: 'https://example.com/a.mp3' }],
    }));
    await waitFor(() => expect(onSnackbar).toHaveBeenCalledWith(expect.objectContaining({
      severity: 'success',
      message: 'Imported 1 episode · 1 already in your library',
    })));
    expect(screen.getByRole('checkbox', { name: /select episode 1/i })).not.toBeChecked();
  });

  it('marks imported rows as in the library without reading the feed again', async () => {
    let feedReads = 0;
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, () => {
        feedReads += 1;
        return HttpResponse.json(
          makeFeedEpisodesPage({ feedItemCount: 2, items: items(2) }),
        );
      }),
      http.post(`${API_BASE}/podcast/episodes/from-feed/bulk`, () =>
        HttpResponse.json({
          seriesId: SERIES_ID, createdCount: 1, existingCount: 0, failedCount: 0,
          items: [{ guid: 'guid-1', status: 'created', episodeId: 'ep-new', title: 'Episode 1' }],
        }),
      ),
    );

    const { user, onSnackbar } = renderDialog();
    await user.click(await screen.findByRole('checkbox', { name: /select episode 1/i }));
    await user.click(screen.getByRole('button', { name: /import selected \(1\)/i }));

    expect(await screen.findByRole('button', { name: /view episode 1/i })).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /select episode 2/i })).toBeInTheDocument();
    await waitFor(() => expect(onSnackbar).toHaveBeenCalled());
    expect(feedReads).toBe(1);
  });

  it('keeps the episodes on screen when "Load More" is rate limited (429)', async () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {});
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, ({ request }) => {
        const offset = Number(new URL(request.url).searchParams.get('offset'));
        if (offset > 0) return new HttpResponse(null, { status: 429 });
        return HttpResponse.json(makeFeedEpisodesPage({ feedItemCount: 60, items: items(50) }));
      }),
    );

    const { user } = renderDialog();
    await user.click(await screen.findByRole('button', { name: /load more/i }));

    expect(await screen.findByText(/too many requests in the last minute/i)).toBeInTheDocument();
    expect(screen.getByText('Episode 1')).toBeInTheDocument();
    consoleError.mockRestore();
  });

  it('selects every importable row shown with "Select all shown"', async () => {
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, () =>
        HttpResponse.json(
          makeFeedEpisodesPage({
            feedItemCount: 3,
            items: [
              ...items(2),
              makeFeedEpisodeItem({ title: 'Stored', existingEpisodeId: 'ep-1' }),
            ],
          }),
        ),
      ),
    );

    const { user } = renderDialog();
    await user.click(await screen.findByRole('checkbox', { name: /select all shown/i }));

    expect(screen.getByRole('button', { name: /import selected \(2\)/i })).toBeEnabled();
  });

  it('links stored rows to the library and offers nothing for unidentifiable ones', async () => {
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, () =>
        HttpResponse.json(
          makeFeedEpisodesPage({
            feedItemCount: 2,
            items: [
              makeFeedEpisodeItem({ title: 'Stored', existingEpisodeId: 'ep-1' }),
              makeFeedEpisodeItem({ title: 'Broken Item', importable: false }),
            ],
          }),
        ),
      ),
    );

    renderDialog();

    expect(await screen.findByRole('button', { name: /view stored/i })).toBeInTheDocument();
    const row = screen.getByText('Broken Item').closest('li');
    expect(within(row).queryByRole('checkbox')).not.toBeInTheDocument();
    expect(within(row).queryByRole('button')).not.toBeInTheDocument();
  });

  it('re-reads the feed with refresh=true and starts again from the first page', async () => {
    const requests = [];
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, ({ request }) => {
        const params = new URL(request.url).searchParams;
        requests.push({ offset: params.get('offset'), refresh: params.get('refresh') });
        const refreshed = requests.some((r) => r.refresh === 'true');
        return HttpResponse.json(
          makeFeedEpisodesPage({
            feedItemCount: 1,
            items: [makeFeedEpisodeItem({ guid: 'g', title: refreshed ? 'Brand New Episode' : 'Old Episode' })],
          }),
        );
      }),
    );

    const { user } = renderDialog();
    await screen.findByText('Old Episode');

    await user.click(screen.getByRole('button', { name: /refresh feed/i }));

    expect(await screen.findByText('Brand New Episode')).toBeInTheDocument();
    expect(requests.filter((r) => r.refresh === 'true')).toHaveLength(1);
  });

  it('shows the server message when the feed cannot be read (502)', async () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {});
    server.use(
      http.get(`${API_BASE}/podcast/series/:id/feed-episodes`, () =>
        HttpResponse.json({ error: 'The feed could not be read.' }, { status: 502 }),
      ),
    );

    renderDialog();

    expect(await screen.findByText('The feed could not be read.')).toBeInTheDocument();
    consoleError.mockRestore();
  });
});
