import { createMDX } from 'fumadocs-mdx/next';

const withMDX = createMDX();

/** @type {import('next').NextConfig} */
const config = {
  reactStrictMode: true,
  async rewrites() {
    return [{ source: '/og/home/:lang(en|zh)', destination: '/brand/og-home.webp' }];
  },
};

export default withMDX(config);
