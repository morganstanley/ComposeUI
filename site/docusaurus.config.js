import msGhPagesConfig from '@morganstanley/docusaurus-preset-ms-gh-pages/config';

export default msGhPagesConfig({
  title: 'ComposeUI',
  description:
    'ComposeUI is a .NET based general UI Container and Unified UI and App host which enables the hosting of Web and desktop content.',
  baseUrl: '/ComposeUI/',
  preset: {
    docs: {
      path: 'docs',
      routeBasePath: 'documentation',
      // Keeps the documentation URLs the Gatsby site used.
      versions: { current: { label: 'v0.1.0-alpha.4', path: 'v0.1.0-alpha.4' } },
    },
    architecture: true,
  },
});
