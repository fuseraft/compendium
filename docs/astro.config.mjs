// @ts-check
import { defineConfig } from 'astro/config';
import starlight from '@astrojs/starlight';
import mermaid from 'astro-mermaid';

export default defineConfig({
	site: 'https://fuseraft.ai',
	base: '/compendium',
	integrations: [
		// Before Starlight, so ```mermaid fences become diagrams rather than code blocks.
		mermaid({ theme: 'neutral', autoTheme: true }),
		starlight({
			title: 'Compendium',
			description: 'Turn the documents your organization already has into an agent-curated knowledge catalog in the Open Knowledge Format.',
			logo: { src: './src/assets/logo.svg' },
			favicon: '/favicon.svg',
			social: [{ icon: 'github', label: 'GitHub', href: 'https://github.com/fuseraft/compendium' }],
			editLink: { baseUrl: 'https://github.com/fuseraft/compendium/edit/main/docs/' },
			lastUpdated: true,
			customCss: ['./src/styles/custom.css'],
			sidebar: [
				{
					label: 'Start here',
					items: ['start/install', 'start/quickstart'],
				},
				{
					label: 'Guides',
					items: ['guides/bundles', 'guides/ingestion', 'guides/data-maps', 'guides/chat', 'guides/review', 'guides/submissions', 'guides/web-ui', 'guides/sign-in'],
				},
				{
					label: 'Reference',
					items: ['reference/cli', 'reference/formats', 'reference/configuration', 'reference/api'],
				},
				{ label: 'Security', link: '/security/' },
				{ label: 'How Compendium works', link: '/design/' },
			],
		}),
	],
});
