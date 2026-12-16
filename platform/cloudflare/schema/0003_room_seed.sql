-- Existing rooms keep their original authority and checkpoint.
ALTER TABLE rooms ADD COLUMN seed TEXT CHECK (
  seed IS NULL OR (
    length(seed) BETWEEN 1 AND 20 AND seed NOT GLOB '*[^0-9]*'
    AND (seed = '0' OR substr(seed, 1, 1) <> '0')
    AND (length(seed) < 20 OR seed <= '18446744073709551615')
  )
);
