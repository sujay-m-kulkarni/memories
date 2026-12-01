import { create } from 'zustand';

type Session = {
  unlocked: boolean;
  setUnlocked: (v: boolean) => void;
};

/** Whether the phone lock has been passed in this session. Locks again when the app is closed. */
export const useSession = create<Session>(set => ({
  unlocked: false,
  setUnlocked: unlocked => set({ unlocked }),
}));
