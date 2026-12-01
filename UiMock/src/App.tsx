// The mock page: which mock to show (the 16:9 game screen, or the first phone-only call screen), the theme and
// the colour mode.

import {useState} from 'react';
import {Layout, LayoutContent, LayoutHeader} from '@astryxdesign/core/Layout';
import {LayerProvider} from '@astryxdesign/core/Layer';
import {SegmentedControl, SegmentedControlItem} from '@astryxdesign/core/SegmentedControl';
import {HStack, VStack} from '@astryxdesign/core/Stack';
import {Heading, Text} from '@astryxdesign/core/Text';
import {Theme} from '@astryxdesign/core/theme';
import {defaultThemeSlug, themes, type ThemeSlug} from './astryx-themes';
import GameScreen from './game/GameScreen';
import Phone3DScreen from './game/Phone3DScreen';
import CallScreen from './pages/CallScreen';

type View = 'phone3d' | 'game' | 'phone';

const themeNames: Record<ThemeSlug, string> = {
  rider: '라이더(민트)',
  butter: 'Butter',
  stone: 'Stone',
  neutral: 'Neutral',
  matcha: 'Matcha',
  chocolate: 'Chocolate',
};

export default function App() {
  const [view, setView] = useState<View>('phone3d');
  const [slug, setSlug] = useState<ThemeSlug>(defaultThemeSlug);
  const [mode, setMode] = useState<'light' | 'dark'>('light');
  return (
    <Theme theme={themes[slug]} mode={mode}>
      <LayerProvider>
        <Layout
          header={
            <LayoutHeader hasDivider>
              <HStack hAlign="between" vAlign="center" wrap="wrap" gap={3}>
                <VStack gap={0.5}>
                  <Heading level={1}>배달 라이더 · UI 시안</Heading>
                  <Text type="supporting" color="secondary">
                    Astryx 컴포넌트로 만든 웹 시안이에요. 정해지면 Unity UI로 다시 만들어요.
                  </Text>
                </VStack>
                <HStack gap={3} wrap="wrap">
                  <SegmentedControl label="시안" value={view} onChange={value => setView(value as View)} size="sm">
                    <SegmentedControlItem value="phone3d" label="3D 폰 (16:9)" />
                    <SegmentedControlItem value="game" label="2D 폰 (16:9)" />
                    <SegmentedControlItem value="phone" label="폰만 (첫 시안)" />
                  </SegmentedControl>
                  <SegmentedControl label="테마" value={slug} onChange={value => setSlug(value as ThemeSlug)} size="sm">
                    {(Object.keys(themeNames) as ThemeSlug[]).map(key => (
                      <SegmentedControlItem key={key} value={key} label={themeNames[key]} />
                    ))}
                  </SegmentedControl>
                  <SegmentedControl label="밝기" value={mode} onChange={value => setMode(value as 'light' | 'dark')} size="sm">
                    <SegmentedControlItem value="light" label="밝게" />
                    <SegmentedControlItem value="dark" label="어둡게" />
                  </SegmentedControl>
                </HStack>
              </HStack>
            </LayoutHeader>
          }
          content={
            <LayoutContent padding={4}>
              {view === 'phone3d' ? (
                <Phone3DScreen />
              ) : view === 'game' ? (
                <GameScreen />
              ) : (
                <HStack hAlign="center">
                  <CallScreen />
                </HStack>
              )}
            </LayoutContent>
          }
        />
      </LayerProvider>
    </Theme>
  );
}
