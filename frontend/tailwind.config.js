/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      colors: {
        primary: {
          50: '#effcf9', 100: '#c9f7ee', 200: '#96ecdf', 300: '#5bdbca',
          400: '#2cc2b3', 500: '#12a79b', 600: '#0b877f', 700: '#0c6c67',
          800: '#0d5653', 900: '#0d4745',
        },
        surface: { DEFAULT: '#ffffff', muted: '#f8fafc' },
        risk: { normal: '#15803d', warning: '#b45309', critical: '#b91c1c', unknown: '#475569' },
      },
      fontFamily: { sans: ['Cairo', 'system-ui', 'sans-serif'] },
      borderRadius: { card: '12px' },
      lineHeight: { arabic: '1.7' },
      maxWidth: { content: '1280px' },
    },
  },
  plugins: [],
}
