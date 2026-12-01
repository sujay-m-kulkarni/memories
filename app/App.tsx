import { DarkTheme, NavigationContainer } from '@react-navigation/native';
import { createNativeStackNavigator } from '@react-navigation/native-stack';
import React, { useEffect } from 'react';
import { AppState, StatusBar } from 'react-native';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { AboutScreen } from './src/features/about/AboutScreen';
import { HomeScreen } from './src/features/home/HomeScreen';
import { UnlockScreen } from './src/features/unlock/UnlockScreen';
import type { RootStackParamList } from './src/navigation/types';
import { useSession } from './src/store/session';
import { colors } from './src/theme';

const Stack = createNativeStackNavigator<RootStackParamList>();

const navTheme = {
  ...DarkTheme,
  colors: { ...DarkTheme.colors, background: colors.bg, card: colors.surface, text: colors.ink, primary: colors.primary, border: colors.border },
};

export default function App() {
  const unlocked = useSession(s => s.unlocked);
  const setUnlocked = useSession(s => s.setUnlocked);

  // Lock again whenever the app goes to the background, so the phone lock is asked on return.
  useEffect(() => {
    const sub = AppState.addEventListener('change', state => {
      if (state === 'background') {
        setUnlocked(false);
      }
    });
    return () => sub.remove();
  }, [setUnlocked]);

  return (
    <SafeAreaProvider>
      <StatusBar barStyle="light-content" />
      {unlocked ? (
        <NavigationContainer theme={navTheme}>
          <Stack.Navigator>
            <Stack.Screen name="Home" component={HomeScreen} options={{ headerShown: false }} />
            <Stack.Screen name="About" component={AboutScreen} options={{ title: "About & what's new" }} />
          </Stack.Navigator>
        </NavigationContainer>
      ) : (
        <UnlockScreen />
      )}
    </SafeAreaProvider>
  );
}
