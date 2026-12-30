# WHO'S WATCHING? --- Development Task Tracker

**Project:** Who's Watching?\
**Purpose:** Track all work required to implement the approved gameplay
improvements in the existing Unity project.\
**Status values:** Not Started · In Progress · Blocked · Testing ·
Complete

## Task-tracking rules

-   Do not create replacement systems before auditing the existing
    project.
-   Reuse and extend existing scripts, prefabs, scenes, and managers
    wherever practical.
-   Every task must satisfy its acceptance criteria before being marked
    Complete.
-   Record affected files and dependencies when implementation begins.
-   Commit or back up the project at the end of each completed phase.
-   Do not silently change established gameplay rules; record and
    approve design changes.
-   Keep the existing visibility, punching, movement, respawn, and
    crate-stacking gameplay working unless a change is explicitly
    required.

See [the project audit](Docs/ExpansionAudit.md) and [baseline results](Docs/BaselineVerification.md) for decisions, evidence and rollback instructions. The owner requires every baseline probe to pass before Phase 1.

## Phase 0 --- Existing project audit

  ------------------------------------------------------------------------------------------
  ID          Task                     Priority    Dependencies   Acceptance     Status
                                                                  criteria       
  ----------- ------------------------ ----------- -------------- -------------- -----------
  AUD-01      Inspect Unity version,   Critical    None           Project        Complete
              packages, scenes,                                   structure and  
              prefabs, and project                                dependencies   
              structure                                           documented     

  AUD-02      Identify existing        Critical    AUD-01         Existing       Complete
              player, team, crate,                                systems and    
              pickup, stacking, punch,                            owners         
              visibility, and respawn                             documented     
              systems                                                            

  AUD-03      Map current scripts to   High        AUD-01         Integration    Complete
              scenes and prefabs                                  map completed  

  AUD-04      Identify                 Critical    AUD-01         Ownership and  Complete
              networking/multiplayer                              authority      
              authority model, if                                 model          
              present                                             documented     

  AUD-05      Create a clean baseline  Critical    AUD-01         Existing build Complete
              build and                                           can be         
              backup/version-control                              restored and   
              checkpoint                                          launched       

  AUD-06      Record known bugs and    High        AUD-02         Baseline       Complete
              current gameplay                                    issues         
              behaviour                                           recorded       
  ------------------------------------------------------------------------------------------

## Phase 1 --- Shared crate foundation

[Crate state rules, dependencies, files and test evidence](Docs/CrateLifecycle.md)

  -------------------------------------------------------------------------------------------
  ID          Task                      Priority    Dependencies   Acceptance     Status
                                                                   criteria       
  ----------- ------------------------- ----------- -------------- -------------- -----------
  CRT-01      Define a single crate     Critical    AUD-02         Valid states   Complete
              lifecycle and state model                            and            
                                                                   transitions    
                                                                   documented     

  CRT-02      Implement or adapt        Critical    CRT-01         Every active   Complete
              central crate                                        crate is       
              registration/management                              tracked once   

  CRT-03      Implement unique crate    High        CRT-01         Each crate has Complete
              IDs and crate                                        a stable       
              configuration data                                   unique         
                                                                   identity       

  CRT-04      Implement single-carrier  Critical    CRT-02         A crate cannot Complete
              ownership validation                                 be held by two 
                                                                   players        

  CRT-05      Integrate pickup, carry,  Critical    CRT-02, CRT-04 Existing crate Complete
              drop, and existing                                   interactions   
              stacking behaviour                                   remain         
                                                                   functional     

  CRT-06      Define safe handling for  High        CRT-05         No crate       Complete
              crates on player death,                              remains        
              fall, disconnect, or                                 attached to an 
              respawn                                              invalid player 
  -------------------------------------------------------------------------------------------

## Phase 2 --- Crate spawning and timers

[Configuration and verification](Docs/CrateSupply.md)

  --------------------------------------------------------------------------------------
  ID          Task                Priority    Dependencies   Acceptance      Status
                                                             criteria        
  ----------- ------------------- ----------- -------------- --------------- -----------
  SPA-01      Create reusable map High        CRT-02, AUD-03 Maps provide    Complete
              spawn-point                                    spawn points    
              registration                                   through         
                                                             configuration   

  SPA-02      Implement           Critical    SPA-01         Crates spawn    Complete
              randomized valid                               only at         
              spawn selection                                eligible        
                                                             positions       

  SPA-03      Add spawn           High        SPA-02         Invalid or      Complete
              validation for                                 unfair spawn    
              bases, zones,                                  positions are   
              obstacles, and                                 rejected        
              minimum spacing                                                

  SPA-04      Implement           High        CRT-02         Expired         Complete
              configurable                                   uncollected     
              uncollected-crate                              crates are      
              lifetime                                       safely removed  

  SPA-05      Define              Medium      SPA-04, CRT-05 Dropped crates  Complete
              dropped-crate                                  follow          
              lifetime behaviour                             documented      
                                                             timer rules     

  SPA-06      Prevent duplicate   Critical    SPA-02         Active supply   Complete
              spawn and                                      never exceeds   
              over-capacity                                  mode            
              conditions                                     configuration   
  --------------------------------------------------------------------------------------

## Phase 3 --- Submission zones and scoring

  -------------------------------------------------------------------------------
  ID          Task           Priority    Dependencies   Acceptance    Status
                                                        criteria      
  ----------- -------------- ----------- -------------- ------------- -----------
  SUB-01      Register       High        AUD-03         Each map      Complete
              multiple                                  exposes valid 
              submission                                submission    
              points per map                            points        

  SUB-02      Implement      Critical    SUB-01         One valid     Complete
              random                                    zone is       
              active-zone                               active        
              selection                                 according to  
                                                        rules         

  SUB-03      Implement      High        SUB-02         Zones rotate  Complete
              configurable                              safely        
              zone duration                             without       
              and transition                            invalid       
                                                        submissions   

  SUB-04      Display active High        SUB-02         Players can   Complete
              zone and                                  identify the  
              remaining time                            current       
              to players                                objective     

  SUB-05      Validate       Critical    CRT-01, SUB-02 Only eligible Complete
              submission                                crates can be 
              eligibility                               submitted     
              and crate                                               
              state                                                   

  SUB-06      Award points   Critical    SUB-05         Duplicate     Complete
              exactly once                              scoring is    
              per successful                            impossible    
              submission                                              

  SUB-07      Implement team High        SUB-06         Scores remain Complete
              score and                                 accurate      
              submission                                throughout a  
              statistics                                match         
  -------------------------------------------------------------------------------

## Phase 4 --- Snatching and combat integration

  -------------------------------------------------------------------------------------
  ID          Task                Priority    Dependencies   Acceptance     Status
                                                             criteria       
  ----------- ------------------- ----------- -------------- -------------- -----------
  SNC-01      Define snatch       High        CRT-04         Rules are      Complete
              eligibility, range,                            configurable   
              duration, and                                  and documented 
              cooldown                                                      

  SNC-02      Implement snatch    Critical    SNC-01         Valid attempts Complete
              interaction and                                succeed;       
              interruption rules                             invalid        
                                                             attempts fail  
                                                             safely         

  SNC-03      Transfer crate      Critical    SNC-02         Only one       Complete
              carrier/ownership                              carrier exists 
              atomically                                     after transfer 

  SNC-04      Integrate snatching High        SNC-02         Interrupted    Complete
              with existing                                  interactions   
              punch/stun effects                             resolve        
                                                             correctly      

  SNC-05      Integrate           Critical    CRT-06, SNC-03 No stuck,      Complete
              carried-crate                                  duplicated, or 
              handling with                                  lost           
              punch, fall, and                               references     
              respawn                                                       

  SNC-06      Add snatch          Medium      SNC-02         Players        Complete
              feedback, cooldown                             receive clear  
              feedback, and                                  feedback       
              relevant                                                      
              animation/audio                                               
              hooks                                                         
  -------------------------------------------------------------------------------------

## Phase 5 --- Game mode: Color Rush

  -------------------------------------------------------------------------------------
  ID          Task            Priority    Dependencies     Acceptance       Status
                                                           criteria         
  ----------- --------------- ----------- ---------------- ---------------- -----------
  CLR-01      Define          High        CRT-03           Red/Blue rules   Complete
              team-colour                                  are configurable 
              crate                                                         
              configuration                                                 
              and rules                                                     

  CLR-02      Spawn           Critical    SPA-02, CLR-01   Correct crate    Complete
              team-coloured                                types spawn      
              crates through                                                
              shared spawner                                                

  CLR-03      Implement team  Critical    SNC-03, CLR-01   Stolen crate     Complete
              eligibility and                              changes to the   
              ownership                                    stealing team's  
              conversion on                                type/ownership   
              enemy snatch                                 as designed      

  CLR-04      Configure       High        SUB-05           Teams can submit Complete
              submission                                   eligible crates  
              permissions for                              according to     
              Color Rush                                   rules            

  CLR-05      Implement Color Critical    SUB-06           Submitted crate  Complete
              Rush scoring                                 scoring and      
              and victory                                  winner are       
              conditions                                   correct          

  CLR-06      Test full Color Critical    CLR-01--CLR-05   Match can start, Complete
              Rush match loop                              play, end, and   
                                                           reset cleanly    
  -------------------------------------------------------------------------------------

## Phase 6 --- Game mode: Crate Wars

  ----------------------------------------------------------------------------------------
  ID          Task               Priority    Dependencies     Acceptance       Status
                                                              criteria         
  ----------- ------------------ ----------- ---------------- ---------------- -----------
  WAR-01      Define             High        CRT-03           Crate values are Complete
              neutral/common                                  configurable     
              crate types and                                                  
              point values                                                     

  WAR-02      Implement finite   Critical    SPA-02, SPA-06   Total supply     Complete
              shared crate                                    cannot exceed    
              supply                                          configured limit 

  WAR-03      Ensure both teams  Critical    WAR-01           No               Complete
              can contest all                                 team-exclusive   
              neutral crates                                  ownership at     
                                                              spawn            

  WAR-04      Implement crate    Critical    SUB-06, WAR-01   Correct value    Complete
              point-value                                     awarded once per 
              scoring                                         submission       

  WAR-05      Define             High        WAR-02           Supply behaviour Complete
              exhausted-supply                                is deterministic 
              and lost-crate                                                   
              rules                                                            

  WAR-06      Implement Crate    Critical    WAR-04           Winner is        Complete
              Wars victory                                    determined from  
              conditions                                      valid points     

  WAR-07      Test full Crate    Critical    WAR-01--WAR-06   Match starts,    Complete
              Wars match loop                                 plays, ends, and 
                                                              resets cleanly   
  ----------------------------------------------------------------------------------------

## Phase 7 --- Team sizes and match configuration

  ---------------------------------------------------------------------------------
  ID          Task            Priority    Dependencies   Acceptance     Status
                                                         criteria       
  ----------- --------------- ----------- -------------- -------------- -----------
  TEAM-01     Create          Critical    AUD-04         Mode, map,     Complete
              data-driven                                team size, and 
              match                                      rules are      
              configuration                              selected       
                                                         centrally      

  TEAM-02     Implement 2v2   Critical    TEAM-01        Two players    Complete
              team assignment                            assigned to    
              and validation                             each team      

  TEAM-03     Implement 3v3   High        TEAM-01        Three players  Complete
              team assignment                            assigned to    
              and validation                             each team      

  TEAM-04     Configure team  High        TEAM-02,       Players        Complete
              spawn points                TEAM-03        respawn at     
              and respawn                                valid team     
              routing                                    locations      

  TEAM-05     Test player     High        TEAM-02,       Match handles  Complete
              joins/leaves                TEAM-03        supported      
              and invalid                                player-count   
              team counts                                changes safely 
  ---------------------------------------------------------------------------------

## Phase 8 --- Maps

  ------------------------------------------------------------------------------------
  ID          Task            Priority    Dependencies      Acceptance     Status
                                                            criteria       
  ----------- --------------- ----------- ----------------- -------------- -----------
  MAP-01      Create map      High        TEAM-01           Map            Complete
              specification                                 requirements   
              and spatial                                   documented     
              fairness                                                     
              criteria                                                     

  MAP-02      Build The       High        MAP-01            Traversable,   Complete
              Crossfire for                                 balanced map   
              2v2                                           with required  
                                                            points         

  MAP-03      Build Skybreak  High        MAP-01            Traversable,   Complete
              for 3v3                                       balanced map   
                                                            with required  
                                                            points         

  MAP-04      Build The       Medium      MAP-01            Layout         Complete
              Factory for 2v2                               supports both  
              and 3v3                                       team sizes     

  MAP-05      Add and         Critical    MAP-02--MAP-04,   No missing or  Complete
              validate                    SPA-01, SUB-01    invalid        
              player, crate,                                references     
              and submission                                               
              points per map                                               

  MAP-06      Test map        High        MAP-05            No major       Complete
              boundaries,                                   exploitable or 
              falls,                                        inaccessible   
              navigation, and                               areas          
              spawn fairness                                               
  ------------------------------------------------------------------------------------

## Phase 9 --- UI/UX and polish

  ------------------------------------------------------------------------------------------
  ID          Task                 Priority    Dependencies   Acceptance         Status
                                                              criteria           
  ----------- -------------------- ----------- -------------- ------------------ -----------
  UI-01       Update HUD with      High        SUB-07         Values update      Complete
              match timer and team                            correctly          
              scores                                                             

  UI-02       Display active       High        SUB-04         Zone state is      Complete
              submission point and                            clear              
              countdown                                                          

  UI-03       Display crate timers Medium      SPA-04, WAR-02 Mode-appropriate   Complete
              and remaining common                            information is     
              supply where                                    visible            
              relevant                                                           

  UI-04       Add snatch prompts   Medium      SNC-06         Interaction state  Complete
              and interaction                                 is understandable  
              feedback                                                           

  UI-05       Implement match-end  High        CLR-05, WAR-06 Correct result and Complete
              and results screen                              score are shown    

  UI-06       Add                  Medium      TEAM-01        Selected           Complete
              mode/map/team-size                              configuration      
              selection flow as                               reaches match      
              required by the                                 setup              
              current project                                                    
  ------------------------------------------------------------------------------------------

## Phase 10 --- Integration, testing, and release

  -----------------------------------------------------------------------------------
  ID          Task              Priority    Dependencies   Acceptance     Status
                                                           criteria       
  ----------- ----------------- ----------- -------------- -------------- -----------
  QA-01       Regression-test   Critical    All gameplay   Existing       Complete
              existing movement             phases         behaviour      
              and visibility                               remains intact 
              mechanic                                                    

  QA-02       Regression-test   Critical    All gameplay   Existing       Complete
              punching,                     phases         systems remain 
              respawning, and                              functional     
              crate stacking                                              

  QA-03       Test simultaneous Critical    CRT, SNC, SUB  No duplicate   Complete
              pickup,                                      ownership or   
              snatching, and                               scoring        
              submission edge                                             
              cases                                                       

  QA-04       Test both modes   Critical    CLR, WAR,      All supported  Complete
              across supported              TEAM, MAP      combinations   
              maps and team                                pass           
              sizes                                                       

  QA-05       Test disconnects, High        All gameplay   No stale state Complete
              match resets, and             phases         carries into   
              scene reloads                                next match     

  QA-06       Profile           High        QA-04          Performance    Complete
              performance and                              acceptable for 
              resolve                                      target         
              significant                                  platform       
              regressions                                                 

  QA-07       Create release    Critical    QA-01--QA-06   Build is       Complete
              candidate and                                reproducible   
              final build notes                            and documented 
  -----------------------------------------------------------------------------------

## Revision checks | 27 December 2026

  REV-01      Original prefab art on all three layouts             Testing
  REV-02      Minimap projection and active layout changes         Testing
  REV-03      Walkable routes and independent practice bots        Testing
  REV-04      Choose game mode before team or room setup           Testing

See Docs/Maps.md for the updated map, navigation and menu checks.

## Definition of done

A task is Complete only when: 1. Its implementation is integrated into
the existing project. 2. Its acceptance criteria pass. 3. Relevant
existing gameplay has been regression-tested. 4. No known critical or
blocking bug remains. 5. The changed files and test result are recorded.
6. The phase checkpoint/backup is updated.
