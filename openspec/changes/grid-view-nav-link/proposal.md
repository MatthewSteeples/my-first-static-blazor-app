# Proposal

## Why

The Getting Started tips tell users to "switch to **Grid View** if you track several items at once", but the main navigation has no link to `/Grid`. The only way to reach it is from the Import page, so most users never find it.

## What Changes

- Add a "Grid" entry to the sidebar navigation and the bottom navigation bar, between Home and Settings, linking to `/Grid`.
- The entry is highlighted when the Grid page is open, like the other entries.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `home-dashboard`: "Navigation" gains a Grid entry, and "Grid view" no longer says the grid is only linked from the Import page.

## Impact

- `Client/Layout/NavMenu.razor` and `Client/Layout/NavMenu.razor.css` (hover/active icon colour in the bottom bar).
- The bottom bar goes from 3 to 4 entries on narrow screens.
