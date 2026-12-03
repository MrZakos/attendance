export function cardOf(inside: HTMLElement): HTMLElement {
  const card = inside.closest<HTMLElement>(".MuiCard-root");
  if (card === null) {
    throw new Error("The element is not in a card.");
  }

  return card;
}
