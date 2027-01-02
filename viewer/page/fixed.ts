/** `digits` decimals; what rounds to zero has no minus. */
export const fixed = (value: number, digits: number): string => (+value.toFixed(digits) || 0).toFixed(digits);
