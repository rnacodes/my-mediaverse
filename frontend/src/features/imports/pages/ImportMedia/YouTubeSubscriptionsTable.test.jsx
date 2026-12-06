import { describe, it, expect, vi } from 'vitest';
import { http, HttpResponse } from 'msw';
import { renderWithProviders, screen, waitFor } from '@/test/test-utils';
import { server } from '@/test/mocks/server';
import { API_BASE } from '@/test/mocks/handlers';
import YouTubeSubscriptionsTable from './YouTubeSubscriptionsTable';

vi.setConfig({ testTimeout: 30000 });

const subscriptions = (list) =>
  http.get(`${API_BASE}/youtube/my-subscriptions`, () => HttpResponse.json(list));

const renderTable = () => {
  const onSnackbar = vi.fn();
  const utils = renderWithProviders(<YouTubeSubscriptionsTable enabled onSnackbar={onSnackbar} />);
  return { ...utils, onSnackbar };
};

describe('YouTubeSubscriptionsTable', () => {
  it('links channels already in the library and offers a checkbox for the others', async () => {
    server.use(subscriptions([
      { channelId: 'UCstored', title: 'Stored Channel', importedId: 'mmv-1' },
      { channelId: 'UCnew', title: 'New Channel', importedId: null },
    ]));
    renderTable();

    expect(await screen.findByText('New Channel')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /in library/i })).toHaveAttribute('href', '/youtube-channel/mmv-1');
    expect(screen.getByRole('checkbox', { name: /select new channel/i })).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: /select stored channel/i })).not.toBeInTheDocument();
  });

  it('filters the list by name', async () => {
    server.use(subscriptions([
      { channelId: 'UCa', title: 'Cooking Hour', importedId: null },
      { channelId: 'UCb', title: 'Code Talk', importedId: null },
    ]));
    const { user } = renderTable();

    await screen.findByText('Cooking Hour');
    await user.type(screen.getByLabelText(/filter channels/i), 'code');

    expect(screen.queryByText('Cooking Hour')).not.toBeInTheDocument();
    expect(screen.getByText('Code Talk')).toBeInTheDocument();
  });

  it('imports each selected channel and reports the result', async () => {
    const imported = [];
    server.use(
      subscriptions([
        { channelId: 'UCa', title: 'Alpha', importedId: null },
        { channelId: 'UCb', title: 'Beta', importedId: null },
        { channelId: 'UCc', title: 'Gamma', importedId: null },
      ]),
      http.post(`${API_BASE}/youtubechannel/import/:channelId`, ({ params }) => {
        imported.push(params.channelId);
        return HttpResponse.json({ id: `mmv-${params.channelId}`, title: params.channelId }, { status: 201 });
      }),
    );
    const { user, onSnackbar } = renderTable();

    await user.click(await screen.findByRole('checkbox', { name: /select alpha/i }));
    await user.click(screen.getByRole('checkbox', { name: /select gamma/i }));
    await user.click(screen.getByRole('button', { name: /import selected \(2\)/i }));

    await waitFor(() => expect(onSnackbar).toHaveBeenCalledWith(expect.objectContaining({
      severity: 'success', message: expect.stringMatching(/2 channels imported/),
    })));
    expect(imported).toEqual(['UCa', 'UCc']);
  });

  it('stops when the YouTube quota is used up and says so', async () => {
    const imported = [];
    server.use(
      subscriptions([
        { channelId: 'UCa', title: 'Alpha', importedId: null },
        { channelId: 'UCb', title: 'Beta', importedId: null },
      ]),
      http.post(`${API_BASE}/youtubechannel/import/:channelId`, ({ params }) => {
        imported.push(params.channelId);
        return HttpResponse.json({ error: 'quota', quotaExceeded: true }, { status: 503 });
      }),
    );
    const { user, onSnackbar } = renderTable();

    await user.click(await screen.findByRole('checkbox', { name: /select all shown channels/i }));
    await user.click(screen.getByRole('button', { name: /import selected \(2\)/i }));

    await waitFor(() => expect(onSnackbar).toHaveBeenCalledWith(expect.objectContaining({
      severity: 'warning', message: expect.stringMatching(/quota/i),
    })));
    expect(imported).toEqual(['UCa']);
  });
});
