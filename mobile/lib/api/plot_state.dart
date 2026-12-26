/// Where a piece of land stands, which is its colour on the map.
enum PlotState {
  available('Available'),
  paying('Paying'),
  overdue('Overdue'),
  paid('Fully paid'),

  /// Taken, for people who may not see payments.
  held('Held'),
  kept('Kept by the estate');

  const PlotState(this.label);
  final String label;
}
