import { forwardRef, useState } from 'react';
import { Box, Button, Typography } from '@mui/material';
import { CloudUpload } from '@mui/icons-material';
import { OUTLINED_BUTTON_SX } from './importPageStyles';

/**
 * One dashed drop box for a bookmark export: drop a file on it or pick one with the button.
 * The parent decides whether the file suits this box; this component only reports it.
 */
const BookmarkDropzone = forwardRef(function BookmarkDropzone(
  { label, hint, accept, inputId, testId, compact = false, disabled = false, onFile },
  inputRef,
) {
  const [dragging, setDragging] = useState(false);

  const handleDrop = (event) => {
    event.preventDefault();
    setDragging(false);
    onFile(event.dataTransfer?.files?.[0]);
  };

  return (
    <Box
      onDragOver={(e) => { e.preventDefault(); setDragging(true); }}
      onDragLeave={() => setDragging(false)}
      onDrop={handleDrop}
      data-testid={testId}
      sx={{
        border: '2px dashed',
        borderColor: dragging ? '#90caf9' : 'rgba(255,255,255,0.3)',
        borderRadius: 2,
        p: compact ? 2 : 4,
        textAlign: 'center',
        backgroundColor: dragging ? 'rgba(144, 202, 249, 0.08)' : 'transparent',
        transition: 'border-color 120ms, background-color 120ms',
      }}
    >
      <CloudUpload sx={{ fontSize: compact ? 32 : 48, color: '#90caf9', mb: 1 }} />
      <Typography variant="h6" component="p" sx={{ mb: 0.5 }}>
        {label}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {hint}
      </Typography>
      <input
        ref={inputRef}
        id={inputId}
        type="file"
        accept={accept}
        onChange={(event) => onFile(event.target.files?.[0])}
        style={{ display: 'none' }}
        disabled={disabled}
      />
      <label htmlFor={inputId}>
        <Button variant="outlined" component="span" disabled={disabled} sx={OUTLINED_BUTTON_SX}>
          Choose file
        </Button>
      </label>
    </Box>
  );
});

export default BookmarkDropzone;
