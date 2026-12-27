import { Controller, useFormContext } from 'react-hook-form';
import { Box, FormControlLabel, Checkbox, FormHelperText } from '@mui/material';
import { choiceLabelSx } from '@/shared/form/styles';
import { supportsSkipEnrichment } from './schema';

// Shown on the edit form for the types the scheduled enrichment runs look up.
function SkipEnrichmentField() {
  const { control, watch } = useFormContext();
  const mediaType = watch('mediaType');
  const podcastType = watch('podcastType');

  if (!supportsSkipEnrichment(mediaType, podcastType)) return null;

  return (
    <Box sx={{ mt: 1, mb: 2 }}>
      <Controller
        name="skipEnrichment"
        control={control}
        render={({ field }) => (
          <FormControlLabel
            control={<Checkbox checked={!!field.value} onChange={(e) => field.onChange(e.target.checked)} />}
            label="Skip enrichment"
            sx={choiceLabelSx}
          />
        )}
      />
      <FormHelperText sx={{ color: 'rgba(255, 255, 255, 0.7)', ml: 4 }}>
        Scheduled runs leave this item out. It is checked automatically after three lookups in a row find nothing.
      </FormHelperText>
    </Box>
  );
}

export default SkipEnrichmentField;
