import '@testing-library/jest-dom/vitest';

import { cleanup } from '@testing-library/react';
import { File as NodeFile } from 'node:buffer';

import { resetMockState, server } from './__mocks__/server';

// Since Node 26 the built-in fetch cannot work with jsdom's File and FormData: sending an upload fails with a content-length mismatch,
// and Request.formData() builds its files from the global File, which is jsdom's here. The tests of an upload therefore go through
// two small adapters: the body is rebuilt with Node's own FormData and File before it is sent, and the multipart parser sees Node's File.
const withNativeForms = (sendRequest: typeof fetch): typeof fetch => async (input, init) => {
  if (!(init?.body instanceof FormData)) return sendRequest(input, init);
  const NativeFormData = (await new Response(new URLSearchParams()).formData()).constructor as typeof FormData;
  const native = new NativeFormData();
  for (const [name, value] of init.body.entries()) {
    native.append(
      name,
      typeof value === 'string'
        ? value
        : (new NodeFile([Buffer.from(await value.arrayBuffer())], value.name, { type: value.type }) as unknown as Blob),
    );
  }
  return sendRequest(input, { ...init, body: native });
};

const parseForm = Request.prototype.formData;
Request.prototype.formData = async function formData(this: Request) {
  const jsdomFile = globalThis.File;
  globalThis.File = NodeFile as unknown as typeof File;
  try {
    return await parseForm.call(this);
  } finally {
    globalThis.File = jsdomFile;
  }
};

beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' });
  // After listen, so that the adapter sits in front of the interceptor, which builds its Request from the body it is given.
  globalThis.fetch = withNativeForms(globalThis.fetch);
});
afterEach(() => {
  cleanup();
  server.resetHandlers();
  resetMockState();
});
afterAll(() => server.close());
