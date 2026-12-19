import '@testing-library/jest-dom/vitest';

import { cleanup } from '@testing-library/react';
import { File as NodeFile } from 'node:buffer';

import { resetMockState, server } from './__mocks__/server';

// Node's fetch only reads a File and a FormData of its own: with those of jsdom, a file is sent as the text "[object File]" (Node 26).
// The FormData is the one that a Response of Node gives back.
globalThis.File = NodeFile as unknown as typeof File;
globalThis.FormData = (
  await new Response('a=1', { headers: { 'content-type': 'application/x-www-form-urlencoded' } }).formData()
).constructor as typeof FormData;

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  cleanup();
  server.resetHandlers();
  resetMockState();
});
afterAll(() => server.close());
