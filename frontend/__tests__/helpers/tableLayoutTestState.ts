type RecordedPan = {
  onEndFn?: (event: { translationX: number; translationY: number }) => void;
};

export const recordedPans: RecordedPan[] = [];

export const tableLayoutTestState: {
  width: number;
  user: { role: string; permissions: string[] } | null;
} = {
  width: 1024,
  user: { role: 'Cashier', permissions: ['table.manage'] },
};
