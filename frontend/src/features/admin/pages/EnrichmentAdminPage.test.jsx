import { describe, it, expect, vi } from 'vitest';
import { http, HttpResponse } from 'msw';
import { renderWithProviders, screen, within, waitFor } from '@/test/test-utils';
import { server } from '@/test/mocks/server';
import { API_BASE } from '@/test/mocks/handlers';
import EnrichmentAdminPage from './EnrichmentAdminPage';

vi.setConfig({ testTimeout: 30000 });

const book = {
  id: 'book-1', type: 'Book', title: 'Missing Book', outcome: 'NotFound',
  reason: 'No match on Google Books', lastAttemptAt: '2026-12-20T00:00:00Z',
  notFoundCount: 2, skipEnrichment: false,
};
const note = {
  id: 'note-1', type: 'Note', title: 'Broken Note', slug: 'broken-note', outcome: 'Failed',
  reason: 'The description service did not answer', lastAttemptAt: null,
  notFoundCount: 0, skipEnrichment: false,
};

const listBody = (items) => ({
  items,
  totalCount: items.length,
  page: 1,
  pageSize: 50,
  types: [{ value: 'Book', count: 1 }, { value: 'Note', count: 1 }],
  reasons: [
    { value: 'No match on Google Books', count: 1 },
    { value: 'The description service did not answer', count: 1 },
  ],
});

describe('EnrichmentAdminPage', () => {
  it('lists the items with their outcome, reason and links', async () => {
    server.use(
      http.get(`${API_BASE}/admin/enrichment/attention`, () => HttpResponse.json(listBody([book, note]))),
    );

    renderWithProviders(<EnrichmentAdminPage />, { route: '/admin/enrichment' });

    expect(screen.getByRole('heading', { name: 'Needs attention' })).toBeInTheDocument();
    const bookRow = (await screen.findByRole('link', { name: 'Missing Book' })).closest('tr');
    expect(within(bookRow).getByText('Not found')).toBeInTheDocument();
    expect(within(bookRow).getByText('No match on Google Books')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Missing Book' })).toHaveAttribute('href', '/media/book-1');
    expect(screen.getByRole('link', { name: 'Edit Missing Book' })).toHaveAttribute('href', '/media/book-1/edit');

    const noteRow = screen.getByRole('link', { name: 'Broken Note' }).closest('tr');
    expect(screen.getByRole('link', { name: 'Broken Note' })).toHaveAttribute('href', '/note/note-1');
    expect(within(noteRow).getByText('Never')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Edit Broken Note' })).not.toBeInTheDocument();
  });

  it('sends the chosen type filter to the API', async () => {
    const requested = [];
    server.use(
      http.get(`${API_BASE}/admin/enrichment/attention`, ({ request }) => {
        const type = new URL(request.url).searchParams.get('type');
        requested.push(type);
        return HttpResponse.json(listBody(type === 'Note' ? [note] : [book, note]));
      }),
    );

    const { user } = renderWithProviders(<EnrichmentAdminPage />, { route: '/admin/enrichment' });
    await screen.findByRole('link', { name: 'Missing Book' });

    await user.click(screen.getByRole('combobox', { name: 'Type' }));
    await user.click(await screen.findByRole('option', { name: 'Note (1)' }));

    expect(await screen.findByRole('link', { name: 'Broken Note' })).toBeInTheDocument();
    await vi.waitFor(() => expect(screen.queryByRole('link', { name: 'Missing Book' })).not.toBeInTheDocument());
    expect(requested).toContain('Note');
  });

  it('sets the skip flag from the row button and shows the new state', async () => {
    let skipped = false;
    let sentBody = null;
    server.use(
      http.get(`${API_BASE}/admin/enrichment/attention`, () =>
        HttpResponse.json(listBody([{ ...book, skipEnrichment: skipped }]))),
      http.put(`${API_BASE}/admin/enrichment/attention/book-1/skip`, async ({ request }) => {
        sentBody = await request.json();
        skipped = sentBody.skip;
        return HttpResponse.json({ ...book, skipEnrichment: skipped });
      }),
    );

    const { user } = renderWithProviders(<EnrichmentAdminPage />, { route: '/admin/enrichment' });

    await user.click(await screen.findByRole('button', { name: 'Skip Missing Book' }));

    expect(await screen.findByRole('button', { name: 'Stop skipping Missing Book' })).toBeInTheDocument();
    expect(sentBody).toEqual({ skip: true });
  });

  it('shows a "Needs review" book with a button that marks it as reviewed', async () => {
    const stub = {
      id: 'book-2', type: 'Book', title: 'Clippings Stub', outcome: 'NeedsReview',
      reason: 'Created from a Kindle clippings upload that matched no book or article',
      lastAttemptAt: '2026-12-29T00:00:00Z', notFoundCount: 0, skipEnrichment: false,
    };
    let reviewed = false;
    server.use(
      http.get(`${API_BASE}/admin/enrichment/attention`, () =>
        HttpResponse.json(listBody(reviewed ? [book] : [stub, book]))),
      http.put(`${API_BASE}/admin/enrichment/attention/book-2/reviewed`, () => {
        reviewed = true;
        return HttpResponse.json({ ...stub, outcome: null, reason: null, lastAttemptAt: null });
      }),
    );

    const { user } = renderWithProviders(<EnrichmentAdminPage />, { route: '/admin/enrichment' });

    const row = (await screen.findByText('Clippings Stub')).closest('tr');
    expect(within(row).getByText('Needs review')).toBeInTheDocument();
    // Only the row that waits for review gets the button.
    expect(screen.getAllByRole('button', { name: /as reviewed$/ })).toHaveLength(1);

    await user.click(within(row).getByRole('button', { name: 'Mark Clippings Stub as reviewed' }));

    await waitFor(() => expect(screen.queryByText('Clippings Stub')).not.toBeInTheDocument());
    expect(reviewed).toBe(true);
    expect(screen.getByText('Missing Book')).toBeInTheDocument();
  });

  it('says so when nothing needs attention', async () => {
    server.use(
      http.get(`${API_BASE}/admin/enrichment/attention`, () =>
        HttpResponse.json({ items: [], totalCount: 0, page: 1, pageSize: 50, types: [], reasons: [] })),
    );

    renderWithProviders(<EnrichmentAdminPage />, { route: '/admin/enrichment' });

    expect(await screen.findByText('Nothing needs attention.')).toBeInTheDocument();
  });
});
